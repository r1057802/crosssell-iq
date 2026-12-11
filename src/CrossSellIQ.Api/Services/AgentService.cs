using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace CrossSellIQ.Api.Services;

public sealed class AgentOptions
{
    public const string SectionName = "Agent";

    /// <summary>Gemini model used by the agent. It must support function calling.</summary>
    public string Model { get; set; } = "gemini-3.5-flash-lite";

    /// <summary>Maximum number of model calls per question, to stay within the free-tier limits.</summary>
    public int MaxRounds { get; set; } = 6;
}

public sealed record AgentToolCall(string Name, string Input);

public sealed record AgentReply(string Reply, IReadOnlyList<AgentToolCall> ToolCalls);

/// <summary>Thrown when the Gemini API answers 429: the free-tier quota is used up for now.</summary>
public sealed class AgentRateLimitedException() : Exception("The Gemini API rate limit was reached.");

/// <summary>
/// The AI agent: a Gemini model answers a question about a customer's recommendations by calling the functions
/// in AgentTools. The loop runs here, in the API, through the Gemini REST API (generateContent). The API key comes
/// from the configuration (GEMINI_API_KEY) and is sent in a header, never in the URL.
/// </summary>
public sealed class AgentService(HttpClient http, AgentTools tools, IOptions<AgentOptions> options, IConfiguration configuration)
{
    public const int MaxMessageLength = 1000;
    public const string ApiKeySetting = "GEMINI_API_KEY";
    public static readonly Uri GeminiBaseAddress = new("https://generativelanguage.googleapis.com/v1beta/");

    private const string SystemPrompt = """
        You are the CrossSellIQ assistant. You help a user understand and refine recommendations for one H&M
        customer: which product types and which products the customer is likely to buy in the next 7 days. You use
        only the functions you are given. The functions return data from the CrossSellIQ API.

        Rules:
        - Use only facts from function results. Never invent product types, products, scores, ranks, reasons, or numbers.
        - If a function returns an error or no data, say so plainly.
        - Scores are ranking or popularity scores between 0 and 1, never purchase probabilities. Say this when a
          user asks for a chance or probability.
        - "Personalized" recommendations come from the models; "baseline" recommendations rank by popularity in the last 7 days.
        - "category" means product type (for example Sneakers or Hoodie). A product type or product the customer
          bought before can be recommended again: repeat purchases count.
        - When the user gives a filter (for example "only sneakers and bags" or "only above 0.7"), use
          filter_recommendations.
        - Answer briefly, in plain text without markdown, in the language the user writes in.
        """;

    private string? ApiKey => configuration[ApiKeySetting];

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    public async Task<AgentReply> AskAsync(string message, string? customerId, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("The agent is not configured.");
        }

        var userText = customerId is null ? message : $"Selected customer ID: {customerId}\n\n{message}";
        var contents = new JsonArray { TextContent("user", userText) };
        var toolCalls = new List<AgentToolCall>();

        for (var round = 0; round < options.Value.MaxRounds; round++)
        {
            var response = await GenerateAsync(contents, cancellationToken);
            var content = response["candidates"]?[0]?["content"];
            if (response["promptFeedback"]?["blockReason"] is not null || content?["parts"] is not JsonArray parts)
            {
                // Blocked by Gemini's safety filters, or an empty answer.
                return new AgentReply("I cannot help with that request.", toolCalls);
            }

            var text = new List<string>();
            var functionResponses = new JsonArray();
            foreach (var part in parts.OfType<JsonObject>())
            {
                if (part["functionCall"] is JsonObject call)
                {
                    functionResponses.Add(await RunFunctionAsync(call, toolCalls, cancellationToken));
                }
                else if (part["text"] is JsonValue value && part["thought"]?.GetValue<bool>() != true)
                {
                    text.Add(value.GetValue<string>());
                }
            }

            if (functionResponses.Count == 0)
            {
                return new AgentReply(string.Join("\n", text).Trim(), toolCalls);
            }

            // The model's turn goes back unchanged: newer models attach a thought signature to function calls
            // and reject the next request without it.
            contents.Add(content!.DeepClone());
            contents.Add(new JsonObject { ["role"] = "user", ["parts"] = functionResponses });
        }

        return new AgentReply("I could not finish within the allowed number of steps. Please ask a narrower question.", toolCalls);
    }

    private async Task<JsonObject> RunFunctionAsync(JsonObject call, List<AgentToolCall> toolCalls, CancellationToken cancellationToken)
    {
        var name = call["name"]?.GetValue<string>() ?? "";
        var arguments = call["args"]?.ToJsonString() ?? "{}";
        toolCalls.Add(new AgentToolCall(name, arguments));

        var result = await tools.ExecuteAsync(name, JsonDocument.Parse(arguments).RootElement, cancellationToken);
        var output = result.IsError
            ? new JsonObject { ["error"] = result.Content }
            : ParseObject(result.Content);

        var functionResponse = new JsonObject { ["name"] = name, ["response"] = output };
        if (call["id"] is JsonNode id)
        {
            functionResponse["id"] = id.DeepClone();
        }
        return new JsonObject { ["functionResponse"] = functionResponse };
    }

    private async Task<JsonNode> GenerateAsync(JsonArray contents, CancellationToken cancellationToken)
    {
        var body = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray { new JsonObject { ["text"] = SystemPrompt } } },
            ["contents"] = contents.DeepClone(),
            ["tools"] = new JsonArray { new JsonObject { ["functionDeclarations"] = FunctionDeclarations() } },
            ["generationConfig"] = new JsonObject { ["maxOutputTokens"] = 4096 },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"models/{options.Value.Model}:generateContent")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("x-goog-api-key", ApiKey);

        using var response = await http.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new AgentRateLimitedException();
        }
        if (!response.IsSuccessStatusCode)
        {
            // Goes to the server log only; the error body never contains the API key.
            var error = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"Gemini API returned {(int)response.StatusCode}: {error[..Math.Min(error.Length, 500)]}",
                null, response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken)
            ?? throw new HttpRequestException("Gemini API returned an empty response.");
    }

    private static JsonObject TextContent(string role, string text) =>
        new() { ["role"] = role, ["parts"] = new JsonArray { new JsonObject { ["text"] = text } } };

    // A function response must be a JSON object; anything else is wrapped.
    private static JsonObject ParseObject(string content)
    {
        try
        {
            var node = JsonNode.Parse(content);
            return node as JsonObject ?? new JsonObject { ["output"] = node };
        }
        catch (JsonException)
        {
            return new JsonObject { ["output"] = content };
        }
    }

    private static JsonArray FunctionDeclarations()
    {
        static JsonObject CustomerId() => new() { ["type"] = "string", ["description"] = "The customer's 64-character hexadecimal ID." };
        static JsonObject Mode() => new()
        {
            ["type"] = "string",
            ["enum"] = new JsonArray("personalized", "baseline"),
            ["description"] = "personalized (model) or baseline (popularity). Default personalized.",
        };
        static JsonObject Parameters(JsonObject properties, params string[] required) => new()
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray()),
        };

        return
        [
            new JsonObject
            {
                ["name"] = AgentTools.GetRecommendations,
                ["description"] = "Get the customer's recommended product types (each with popular products of that type) and recommended products for the next 7 days, with score and reason.",
                ["parameters"] = Parameters(new JsonObject
                {
                    ["customer_id"] = CustomerId(),
                    ["mode"] = Mode(),
                    ["limit"] = new JsonObject { ["type"] = "integer", ["description"] = "Number of product types, 1 to 20. Default 5." },
                }, "customer_id"),
            },
            new JsonObject
            {
                ["name"] = AgentTools.FilterRecommendations,
                ["description"] = "Get the customer's recommendations, keeping only the given product types and/or a minimum score. Applies to product types and products.",
                ["parameters"] = Parameters(new JsonObject
                {
                    ["customer_id"] = CustomerId(),
                    ["mode"] = Mode(),
                    ["categories"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["items"] = new JsonObject { ["type"] = "string" },
                        ["description"] = "Product type names to keep, for example [\"Sneakers\", \"Bag\"].",
                    },
                    ["min_score"] = new JsonObject { ["type"] = "number", ["description"] = "Keep only recommendations with at least this score, between 0 and 1." },
                    ["max_results"] = new JsonObject { ["type"] = "integer", ["description"] = "Maximum number of results, 1 to 20." },
                }, "customer_id"),
            },
            new JsonObject
            {
                ["name"] = AgentTools.ExplainRecommendation,
                ["description"] = "Explain one product type (category) or one product (product_code) for the customer: personalized rank, score and reason, and baseline rank and popularity. Give category or product_code.",
                ["parameters"] = Parameters(new JsonObject
                {
                    ["customer_id"] = CustomerId(),
                    ["category"] = new JsonObject { ["type"] = "string", ["description"] = "The product type name, for example \"Sneakers\"." },
                    ["product_code"] = new JsonObject { ["type"] = "string", ["description"] = "The product code, for example \"0706016\"." },
                }, "customer_id"),
            },
            // No parameters: Gemini rejects an object schema with empty properties.
            new JsonObject
            {
                ["name"] = AgentTools.GetModelEvaluation,
                ["description"] = "Get how the personalized models and the popularity baseline scored on the test week, for product types and products.",
            },
        ];
    }
}
