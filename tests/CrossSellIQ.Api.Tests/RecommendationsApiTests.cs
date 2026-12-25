using System.Net;
using System.Net.Http.Json;
using CrossSellIQ.Api.Models;
using CrossSellIQ.Api.Repositories;
using DuckDB.NET.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CrossSellIQ.Api.Tests;

/// <summary>Runs the real HTTP pipeline (routing, controller, error handling) with a fake repository.</summary>
public class RecommendationsApiTests
{
    private static HttpClient CreateClient<TRepository>() where TRepository : class, IRecommendationRepository
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddScoped<IRecommendationRepository, TRepository>()));
        return factory.CreateClient();
    }

    [Fact]
    public async Task ValidCustomer_Returns200WithRecommendations()
    {
        using var client = CreateClient<FakeRecommendationRepository>();

        var response = await client.GetAsync($"/api/recommendations/{FakeRecommendationRepository.CustomerWithHistory}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<RecommendationResponse>();
        Assert.NotNull(body);
        Assert.Equal(FakeRecommendationRepository.CustomerWithHistory, body.CustomerId);
        Assert.NotEmpty(body.Recommendations);
    }

    [Fact]
    public async Task UnknownCustomer_Returns404()
    {
        using var client = CreateClient<FakeRecommendationRepository>();

        var response = await client.GetAsync($"/api/recommendations/{FakeRecommendationRepository.UnknownCustomer}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/recommendations/abc")]
    [InlineData("/api/recommendations/%20")]
    [InlineData($"/api/recommendations/{FakeRecommendationRepository.CustomerWithHistory}?limit=0")]
    [InlineData($"/api/recommendations/{FakeRecommendationRepository.CustomerWithHistory}?limit=abc")]
    [InlineData($"/api/recommendations/{FakeRecommendationRepository.CustomerWithHistory}?mode=magic")]
    public async Task InvalidInput_Returns400(string url)
    {
        using var client = CreateClient<FakeRecommendationRepository>();

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UnavailableDatabase_Returns503WithoutInternalDetails()
    {
        using var client = CreateClient<UnavailableRecommendationRepository>();

        var response = await client.GetAsync($"/api/recommendations/{FakeRecommendationRepository.CustomerWithHistory}");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("locked", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PersonalizedMode_Returns200WithModelRanking()
    {
        using var client = CreateClient<FakeRecommendationRepository>();

        var body = await client.GetFromJsonAsync<RecommendationResponse>(
            $"/api/recommendations/{FakeRecommendationRepository.CustomerWithHistory}?mode=personalized");

        Assert.NotNull(body);
        Assert.Equal("personalized", body.Mode);
        Assert.Equal("Bikini top", body.Recommendations[0].Category);
    }

    [Fact]
    public async Task ModelEvaluation_Returns200()
    {
        using var client = CreateClient<FakeRecommendationRepository>();

        var rows = await client.GetFromJsonAsync<List<ModelEvaluation>>("/api/model-evaluation");

        Assert.NotNull(rows);
        Assert.Contains(rows, r => r.Model == "boosting" && r.Chosen);
    }

    [Fact]
    public async Task PredictionRequired_AllowsComparingBothModesForTheSameCustomer()
    {
        using var client = CreateClient<FakeRecommendationRepository>();
        foreach (var mode in new[] { "personalized", "baseline" })
        {
            var result = await client.GetFromJsonAsync<RecommendationResponse>(
                $"/api/recommendations/{FakeRecommendationRepository.CustomerWithHistory}?mode={mode}&requirePrediction=true");
            Assert.NotNull(result);
            Assert.Equal(mode, result.Mode);
            Assert.NotEmpty(result.Recommendations);
            Assert.NotEmpty(result.Products);
        }
    }

    [Theory]
    [InlineData("personalized", FakeRecommendationRepository.CustomerWithoutHistory)]
    [InlineData("personalized", FakeRecommendationRepository.CustomerWithoutModelProducts)]
    [InlineData("baseline", FakeRecommendationRepository.CustomerWithoutHistory)]
    [InlineData("baseline", FakeRecommendationRepository.CustomerWithoutModelProducts)]
    public async Task PredictionRequired_RejectsCustomersWithoutBothRankings(string mode, string id)
    {
        using var client = CreateClient<FakeRecommendationRepository>();
        using var response = await client.GetAsync($"/api/recommendations/{id}?mode={mode}&requirePrediction=true");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Prediction unavailable", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ExampleCustomers_RequireBothPredictionsAndACompletedRun()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.duckdb");
        try
        {
            void Execute(string sql)
            {
                using var db = new DuckDBConnection(new DuckDBConnectionStringBuilder { DataSource = path }.ConnectionString);
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }

            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                builder.UseSetting("Database:Path", path));
            using var client = factory.CreateClient();
            async Task<List<ExampleCustomer>> Examples() =>
                await client.GetFromJsonAsync<List<ExampleCustomer>>("/api/example-customers")
                    ?? throw new InvalidOperationException("Expected a list of example customers.");

            Execute("""
                CREATE SCHEMA gold;
                CREATE TABLE gold.example_customers (customer_id VARCHAR, purchased_category_count BIGINT);
                INSERT INTO gold.example_customers VALUES ('both', 3), ('types', 2), ('products', 1), ('neither', 0);
                CREATE TABLE gold.model_recommendations (customer_id VARCHAR);
                INSERT INTO gold.model_recommendations VALUES ('both'), ('both'), ('types');
                """);
            Assert.Empty(await Examples());

            Execute("""
                CREATE TABLE gold.model_product_recommendations (customer_id VARCHAR);
                INSERT INTO gold.model_product_recommendations VALUES ('both'), ('both'), ('products');
                """);
            Assert.Equal("both", Assert.Single(await Examples()).CustomerId);

            Execute("CREATE TABLE gold.ml_run AS SELECT false AS completed");
            Assert.Empty(await Examples());
            Execute("UPDATE gold.ml_run SET completed = true");
            Assert.Equal("both", Assert.Single(await Examples()).CustomerId);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ExampleCustomers_Returns200()
    {
        using var client = CreateClient<FakeRecommendationRepository>();

        var customers = await client.GetFromJsonAsync<List<ExampleCustomer>>("/api/example-customers");

        Assert.NotNull(customers);
        Assert.Equal(2, customers.Count);
    }
}
