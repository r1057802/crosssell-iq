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
/// called: the agent tests use a fake Gemini that returns fixed answers, and the endpoint tests stop before the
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
    public async Task Endpoint_OversizedJsonBody_Returns413BeforeCallingAgent()
    {
        // TestServer does not enforce RequestSizeLimit. Use Kestrel on a temporary port.
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting(AgentService.ApiKeySetting, ""));
        factory.UseKestrel(0);
        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/agent", new { message = new string('a', 16_384) });

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(413, problem.RootElement.GetProperty("status").GetInt32());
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
    public async Task Agent_UsesSelectedCustomerAndKeepsResultsLocal()
    {
        var customer = FakeRecommendationRepository.CustomerWithHistory;
        var gemini = new FakeGemini((HttpStatusCode.OK, ModelTurn(new
        {
            functionCall = new { name = AgentTools.FilterRecommendations, args = new
                { customer_id = FakeRecommendationRepository.UnknownCustomer, categories = new[] { "Sneakers" } } }
        })));
        var reply = await CreateAgent(gemini).AskAsync($"only shoes {customer}", customer, default);
        Assert.Contains("Sneakers", reply.Reply);
        Assert.DoesNotContain("Bikini top", reply.Reply);
        Assert.DoesNotContain("customer_id", Assert.Single(reply.ToolCalls).Input);
        var request = Assert.Single(gemini.Requests);
        Assert.Equal("test-key", request.ApiKey);
        Assert.DoesNotContain("test-key", request.Uri.ToString());
        Assert.DoesNotContain(customer, request.Body.ToJsonString());
    }

    [Fact]
    public async Task Agent_ExplainsUsingServerData()
    {
        var call = ModelTurn(new { functionCall = new { name = AgentTools.ExplainRecommendation,
            args = new { category = "Sweater", language = "nl" } } });
        var reply = await CreateAgent(new FakeGemini((HttpStatusCode.OK, call)))
            .AskAsync("Waarom?", FakeRecommendationRepository.CustomerWithHistory, default);
        Assert.Contains("Sweater", reply.Reply);
        Assert.Contains("#2", reply.Reply);
        Assert.Contains("Eerder gekocht.", reply.Reply);
    }

    [Fact]
    public async Task Agent_IgnoresUnsupportedFreeText()
    {
        var gemini = new FakeGemini((HttpStatusCode.OK, ModelTurn(new { text = "Invented 99%" })));
        var reply = await CreateAgent(gemini).AskAsync("what score?", null, default);
        Assert.DoesNotContain("99%", reply.Reply);
        Assert.Empty(reply.ToolCalls);
    }

    [Fact]
    public async Task Agent_DoesNotLogProviderErrorBody()
    {
        var gemini = new FakeGemini((HttpStatusCode.BadRequest, "private provider message"));
        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            CreateAgent(gemini).AskAsync("test", null, default));
        Assert.DoesNotContain("private provider message", error.ToString());
    }

    [Fact]
    public async Task Agent_ReportsMissingCustomerLocally()
    {
        var call = ModelTurn(new { functionCall = new { name = AgentTools.GetRecommendations } });
        var gemini = new FakeGemini((HttpStatusCode.OK, call));
        var reply = await CreateAgent(gemini).AskAsync("recommendations?", FakeRecommendationRepository.UnknownCustomer, default);
        Assert.Equal("Unknown customer.", reply.Reply);
        Assert.Single(gemini.Requests);
    }

    [Fact]
    public async Task Endpoint_LimitsRepeatedRequests()
    {
        using var client = CreateClient(null);
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync("/api/agent", new { message = "test" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/agent", new { message = "test" })).StatusCode);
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
