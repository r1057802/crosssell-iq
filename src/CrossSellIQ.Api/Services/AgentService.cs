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
}

public sealed record AgentToolCall(string Name, string Input);

public sealed record AgentReply(string Reply, IReadOnlyList<AgentToolCall> ToolCalls);

/// <summary>Thrown when the Gemini API answers 429: the free-tier quota is used up for now.</summary>
public sealed class AgentRateLimitedException() : Exception("The Gemini API rate limit was reached.");

/// <summary>
/// The AI agent: a Gemini model answers a question about a customer's recommendations by calling the functions
/// in AgentTools. The API asks for a function selection through the Gemini REST API (generateContent). The API key comes
/// from the configuration (GEMINI_API_KEY) and is sent in a header, never in the URL.
/// </summary>
public sealed class AgentService(HttpClient http, AgentTools tools, IOptions<AgentOptions> options, IConfiguration configuration)
{
    public const int MaxMessageLength = 1000;
    public const string ApiKeySetting = "GEMINI_API_KEY";
    public static readonly Uri GeminiBaseAddress = new("https://generativelanguage.googleapis.com/v1beta/");

    private const string SystemPrompt = """
        Choose the appropriate CrossSellIQ function for the question. The server supplies the selected
        customer. Use filter_recommendations for filters, explain_recommendation for a specific item,
        get_customer_recommendations for lists, and get_model_evaluation for test performance.
        Translate type names to English H&M product types. Express percentages as fractions.
        Scores measure ranking or popularity, never purchase probability. Only call functions for relevant
        questions. Set language to nl for Dutch questions and en otherwise.
        """;

    private string? ApiKey => configuration[ApiKeySetting];

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    public async Task<AgentReply> AskAsync(string message, string? customerId, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("The agent is not configured.");
        }

        // A pasted customer ID is local context too. Never pass it to the provider.
        var sanitized = System.Text.RegularExpressions.Regex.Replace(message, "[0-9a-fA-F]{64}", "[customer]");
        var response = await GenerateAsync(new JsonArray { TextContent("user", sanitized) }, cancellationToken);
        if (response["promptFeedback"]?["blockReason"] is not null ||
            response["candidates"] is not JsonArray { Count: > 0 } candidates ||
            candidates[0]?["content"]?["parts"] is not JsonArray parts)
        {
            return new AgentReply("I cannot help with that request.", []);
        }

        var calls = new List<AgentToolCall>();
        var answers = new List<string>();
        foreach (var call in parts.OfType<JsonObject>().Select(p => p["functionCall"]).OfType<JsonObject>().Take(3))
        {
            var name = call["name"]?.GetValue<string>();
            if (name is not (AgentTools.GetRecommendations or AgentTools.FilterRecommendations
                or AgentTools.ExplainRecommendation or AgentTools.GetModelEvaluation))
            {
                continue;
            }

            var args = call["args"] as JsonObject ?? new JsonObject();
            args.Remove("customer_id");
            var dutch = args["language"]?.GetValue<string>() == "nl";
            if (name != AgentTools.GetModelEvaluation && customerId is null)
            {
                answers.Add(dutch ? "Selecteer eerst een klant." : "Select a customer first.");
                continue;
            }
            calls.Add(new AgentToolCall(name, args.ToJsonString()));
            args["customer_id"] = customerId;
            var result = await tools.ExecuteAsync(name, JsonSerializer.SerializeToElement(args), cancellationToken);
            answers.Add(AgentAnswer.Format(name, result, dutch));
        }
        // Free text from Gemini is never evidence for a recommendation.
        return new AgentReply(answers.Count == 0 ? "Ask about recommendations or model results."
            : string.Join("\n\n", answers), calls);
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
            throw new HttpRequestException("Gemini request failed.", null, response.StatusCode);
        }

        return await response.Content.ReadFromJsonAsync<JsonNode>(cancellationToken)
            ?? throw new HttpRequestException("Gemini API returned an empty response.");
    }

    private static JsonObject TextContent(string role, string text) =>
        new() { ["role"] = role, ["parts"] = new JsonArray { new JsonObject { ["text"] = text } } };

    private static JsonArray FunctionDeclarations()
    {
        static JsonObject Language() => new()
        {
            ["type"] = "string", ["enum"] = new JsonArray("nl", "en")
        };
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
                    ["language"] = Language(),
                    ["mode"] = Mode(),
                    ["limit"] = new JsonObject { ["type"] = "integer", ["description"] = "Number of product types, 1 to 20. Default 5." },
                }, "language"),
            },
            new JsonObject
            {
                ["name"] = AgentTools.FilterRecommendations,
                ["description"] = "Get the customer's recommendations, keeping only the given product types and/or a minimum score. Applies to product types and products.",
                ["parameters"] = Parameters(new JsonObject
                {
                    ["language"] = Language(),
                    ["mode"] = Mode(),
                    ["categories"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["items"] = new JsonObject { ["type"] = "string" },
                        ["description"] = "Product type names to keep, for example [\"Sneakers\", \"Bag\"].",
                    },
                    ["min_score"] = new JsonObject { ["type"] = "number", ["description"] = "Keep only recommendations with at least this score, between 0 and 1." },
                    ["max_results"] = new JsonObject { ["type"] = "integer", ["description"] = "Maximum number of results, 1 to 20." },
                }, "language"),
            },
            new JsonObject
            {
                ["name"] = AgentTools.ExplainRecommendation,
                ["description"] = "Explain one product type (category) or one product (product_code) for the customer: personalized rank, score and reason, and baseline rank and popularity. Give category or product_code.",
                ["parameters"] = Parameters(new JsonObject
                {
                    ["language"] = Language(),
                    ["category"] = new JsonObject { ["type"] = "string", ["description"] = "The product type name, for example \"Sneakers\"." },
                    ["product_code"] = new JsonObject { ["type"] = "string", ["description"] = "The product code, for example \"0706016\"." },
                }, "language"),
            },
            new JsonObject
            {
                ["name"] = AgentTools.GetModelEvaluation,
                ["parameters"] = Parameters(new JsonObject { ["language"] = Language() }, "language"),
                ["description"] = "Get how the personalized models and the popularity baseline scored on the test week, for product types and products.",
            },
        ];
    }
}
