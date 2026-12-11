using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrossSellIQ.Api.Repositories;
using CrossSellIQ.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrossSellIQ.Api.Tests;

/// <summary>
/// Tests the agent's functions, the agent loop, and the endpoint's validation. The real Gemini API is never
/// called: the loop tests use a fake Gemini that returns fixed answers, and the endpoint tests stop before the
/// model is reached.
/// </summary>
public class AgentTests
{
    private readonly AgentTools _tools = new(new RecommendationService(new FakeRecommendationRepository()));

    private static JsonElement Input(object value) => JsonSerializer.SerializeToElement(value);

    private static JsonElement Parse(AgentTools.ToolResult result) => JsonDocument.Parse(result.Content).RootElement;

    [Fact]
    public async Task Filter_KeepsOnlyRequestedCategories()
    {
        var result = await _tools.ExecuteAsync(AgentTools.FilterRecommendations,
            Input(new { customer_id = FakeRecommendationRepository.CustomerWithHistory, categories = new[] { "sneakers" } }), default);

        Assert.False(result.IsError);
        var body = Parse(result).GetProperty("result");
        var categories = body.GetProperty("recommendations").EnumerateArray().Select(r => r.GetProperty("category").GetString());
        Assert.Equal(["Sneakers"], categories);
        var productTypes = body.GetProperty("products").EnumerateArray().Select(p => p.GetProperty("type").GetString());
        Assert.Equal(["Sneakers"], productTypes);
    }

    [Fact]
    public async Task Filter_AppliesMinimumScore()
    {
        var result = await _tools.ExecuteAsync(AgentTools.FilterRecommendations,
            Input(new { customer_id = FakeRecommendationRepository.CustomerWithHistory, min_score = 0.7 }), default);

        var scores = Parse(result).GetProperty("result").GetProperty("recommendations").EnumerateArray()
            .Select(r => r.GetProperty("score").GetDouble()).ToList();
        Assert.NotEmpty(scores);
        Assert.All(scores, score => Assert.True(score >= 0.7));
    }

    [Fact]
    public async Task Explain_SaysWhenProductTypeWasBoughtBefore()
    {
        var bought = Parse(await _tools.ExecuteAsync(AgentTools.ExplainRecommendation,
            Input(new { customer_id = FakeRecommendationRepository.CustomerWithHistory, category = "Bag" }), default));
        Assert.True(bought.GetProperty("boughtBefore").GetBoolean());
        Assert.Equal(JsonValueKind.Null, bought.GetProperty("personalized").ValueKind);

        // Bought before and still recommended: repeat purchases count.
        var repeat = Parse(await _tools.ExecuteAsync(AgentTools.ExplainRecommendation,
            Input(new { customer_id = FakeRecommendationRepository.CustomerWithHistory, category = "Sweater" }), default));
        Assert.True(repeat.GetProperty("boughtBefore").GetBoolean());
        Assert.Equal(2, repeat.GetProperty("personalized").GetProperty("rank").GetInt32());
    }

    [Fact]
    public async Task Explain_Product_ReturnsRankAndReason()
    {
        var result = await _tools.ExecuteAsync(AgentTools.ExplainRecommendation,
            Input(new { customer_id = FakeRecommendationRepository.CustomerWithHistory, product_code = "0222222" }), default);

        var personalized = Parse(result).GetProperty("personalized");
        Assert.Equal(2, personalized.GetProperty("rank").GetInt32());
        Assert.Equal(RecommendationService.ReasonTexts["popular_in_age_group"], personalized.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Explain_WithoutCategoryOrProduct_ReturnsToolError()
    {
        var result = await _tools.ExecuteAsync(AgentTools.ExplainRecommendation,
            Input(new { customer_id = FakeRecommendationRepository.CustomerWithHistory }), default);

        Assert.True(result.IsError);
    }

    [Fact]
    public async Task Explain_ReturnsRankScoreAndReasonFromTheModel()
    {
        var result = await _tools.ExecuteAsync(AgentTools.ExplainRecommendation,
            Input(new { customer_id = FakeRecommendationRepository.CustomerWithHistory, category = "Bikini top" }), default);

        var personalized = Parse(result).GetProperty("personalized");
        Assert.Equal(1, personalized.GetProperty("rank").GetInt32());
        Assert.Equal(RecommendationService.ReasonTexts["similar_customers"], personalized.GetProperty("reason").GetString());
    }

    [Theory]
    [InlineData(FakeRecommendationRepository.UnknownCustomer)]
    [InlineData("not-a-hash")]
    public async Task UnknownOrInvalidCustomer_ReturnsToolError(string customerId)
    {
        var result = await _tools.ExecuteAsync(AgentTools.GetRecommendations, Input(new { customer_id = customerId }), default);

        Assert.True(result.IsError);
    }

    [Fact]
    public async Task MissingArgumentAndUnknownTool_ReturnToolErrors()
    {
        Assert.True((await _tools.ExecuteAsync(AgentTools.GetRecommendations, Input(new { }), default)).IsError);
        Assert.True((await _tools.ExecuteAsync("delete_everything", Input(new { }), default)).IsError);
    }

    private static HttpClient CreateClient(string? apiKey)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting(AgentService.ApiKeySetting, apiKey ?? "");
            builder.ConfigureTestServices(services =>
                services.AddScoped<IRecommendationRepository, FakeRecommendationRepository>());
        });
        return factory.CreateClient();
    }

    [Fact]
    public async Task Endpoint_WithoutApiKey_Returns503()
    {
        using var client = CreateClient(apiKey: null);

        var response = await client.PostAsJsonAsync("/api/agent", new { message = "only accessories" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Endpoint_EmptyMessage_Returns400(string message)
    {
        using var client = CreateClient(apiKey: "test-key-not-used");

        var response = await client.PostAsJsonAsync("/api/agent", new { message });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Endpoint_TooLongMessageOrInvalidCustomer_Returns400()
    {
        using var client = CreateClient(apiKey: "test-key-not-used");

        var tooLong = await client.PostAsJsonAsync("/api/agent", new { message = new string('a', AgentService.MaxMessageLength + 1) });
        var badCustomer = await client.PostAsJsonAsync("/api/agent", new { message = "hi", customerId = "abc" });

        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badCustomer.StatusCode);
    }

    /// <summary>Stands in for the Gemini API: returns the queued responses in order and keeps every request.</summary>
    private sealed class FakeGemini(params (HttpStatusCode Status, string Body)[] responses) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _responses = new(responses);

        public List<(Uri Uri, string? ApiKey, JsonNode Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var apiKey = request.Headers.TryGetValues("x-goog-api-key", out var values) ? values.Single() : null;
            Requests.Add((request.RequestUri!, apiKey, JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!));
            var (status, body) = _responses.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private AgentService CreateAgent(FakeGemini gemini)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [AgentService.ApiKeySetting] = "test-key" })
            .Build();
        var http = new HttpClient(gemini) { BaseAddress = AgentService.GeminiBaseAddress };
        return new AgentService(http, _tools, Options.Create(new AgentOptions()), configuration);
    }

    private static string ModelTurn(object part) =>
        JsonSerializer.Serialize(new { candidates = new[] { new { content = new { role = "model", parts = new[] { part } } } } });

    [Fact]
    public async Task Agent_RunsRequestedFunctionAndReturnsFinalAnswer()
    {
        var functionCall = ModelTurn(new
        {
            functionCall = new { name = AgentTools.FilterRecommendations, args = new { customer_id = FakeRecommendationRepository.CustomerWithHistory, categories = new[] { "Sneakers" } } },
            thoughtSignature = "signature-1",
        });
        var gemini = new FakeGemini((HttpStatusCode.OK, functionCall), (HttpStatusCode.OK, ModelTurn(new { text = "Only Sneakers is left." })));

        var reply = await CreateAgent(gemini).AskAsync("only shoes", FakeRecommendationRepository.CustomerWithHistory, default);

        Assert.Equal("Only Sneakers is left.", reply.Reply);
        Assert.Equal([AgentTools.FilterRecommendations], reply.ToolCalls.Select(call => call.Name));
        Assert.Equal(2, gemini.Requests.Count);
        Assert.All(gemini.Requests, request =>
        {
            Assert.Equal("test-key", request.ApiKey);
            Assert.DoesNotContain("test-key", request.Uri.ToString());
        });

        // The second request sends the model's turn back with its signature, then the function result.
        var contents = gemini.Requests[1].Body["contents"]!.AsArray();
        Assert.Equal("signature-1", contents[1]!["parts"]![0]!["thoughtSignature"]!.GetValue<string>());
        var functionResponse = contents[2]!["parts"]![0]!["functionResponse"]!;
        Assert.Equal(AgentTools.FilterRecommendations, functionResponse["name"]!.GetValue<string>());
        Assert.Contains("Sneakers", functionResponse["response"]!.ToJsonString());
        Assert.DoesNotContain("Bikini top", functionResponse["response"]!.ToJsonString());
    }

    [Fact]
    public async Task Agent_PassesFunctionErrorsBackToTheModel()
    {
        var functionCall = ModelTurn(new { functionCall = new { name = AgentTools.GetRecommendations, args = new { customer_id = FakeRecommendationRepository.UnknownCustomer } } });
        var gemini = new FakeGemini((HttpStatusCode.OK, functionCall), (HttpStatusCode.OK, ModelTurn(new { text = "That customer is unknown." })));

        var reply = await CreateAgent(gemini).AskAsync("recommendations?", null, default);

        Assert.Equal("That customer is unknown.", reply.Reply);
        var response = gemini.Requests[1].Body["contents"]![2]!["parts"]![0]!["functionResponse"]!["response"]!;
        Assert.NotNull(response["error"]);
    }

    [Fact]
    public async Task Agent_GeminiRateLimit_ThrowsRateLimitedException()
    {
        var gemini = new FakeGemini((HttpStatusCode.TooManyRequests, "{}"));

        await Assert.ThrowsAsync<AgentRateLimitedException>(() => CreateAgent(gemini).AskAsync("hi", null, default));
    }

    [Fact]
    public async Task Agent_BlockedPrompt_ReturnsRefusalWithoutCallingFunctions()
    {
        var gemini = new FakeGemini((HttpStatusCode.OK, JsonSerializer.Serialize(new { promptFeedback = new { blockReason = "SAFETY" } })));

        var reply = await CreateAgent(gemini).AskAsync("something unsafe", null, default);

        Assert.Equal("I cannot help with that request.", reply.Reply);
        Assert.Empty(reply.ToolCalls);
    }
}
