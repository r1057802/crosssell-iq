using System.Net;
using DuckDB.NET.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace CrossSellIQ.Api.Tests;

public class HealthTests
{
    [Theory]
    [InlineData("missing", HttpStatusCode.ServiceUnavailable)]
    [InlineData("empty", HttpStatusCode.ServiceUnavailable)]
    [InlineData("incomplete", HttpStatusCode.ServiceUnavailable)]
    [InlineData("complete", HttpStatusCode.OK)]
    public async Task ReadinessRequiresBothLevels(string state, HttpStatusCode expected)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.duckdb");
        try
        {
            using (var db = new DuckDBConnection(new DuckDBConnectionStringBuilder { DataSource = path }.ConnectionString))
            {
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = """
                    CREATE SCHEMA gold;
                    CREATE TABLE gold.customers AS SELECT 1 AS id;
                    CREATE TABLE gold.customer_categories AS SELECT 1 AS id;
                    CREATE TABLE gold.category_popularity AS SELECT 1 AS id;
                    CREATE TABLE gold.category_top_products AS SELECT 1 AS id;
                    CREATE TABLE gold.top_products AS SELECT 1 AS id;
                    CREATE TABLE gold.example_customers AS SELECT 1 AS id;
                    CREATE TABLE gold.model_recommendations AS SELECT 1 AS id;
                    CREATE TABLE gold.model_evaluation AS
                        SELECT 'test' AS split, true AS chosen, 'category' AS level, 5 AS k
                        UNION ALL SELECT 'test', true, 'product', 12;
                    """;
                command.ExecuteNonQuery();
                if (state == "incomplete")
                {
                    command.CommandText = "CREATE TABLE gold.ml_run AS SELECT false AS completed";
                    command.ExecuteNonQuery();
                }
                if (state != "missing")
                {
                    command.CommandText = "CREATE TABLE gold.model_product_recommendations AS SELECT 1 AS id" +
                        (state == "empty" ? " WHERE false" : "");
                    command.ExecuteNonQuery();
                }
            }

            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                builder.UseSetting("Database:Path", path));
            using var client = factory.CreateClient();
            Assert.Equal(expected, (await client.GetAsync("/health")).StatusCode);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
