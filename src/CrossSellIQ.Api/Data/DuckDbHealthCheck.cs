using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CrossSellIQ.Api.Data;

public sealed class DuckDbHealthCheck(DuckDbConnectionFactory connectionFactory, ILogger<DuckDbHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(connectionFactory.DatabasePath))
        {
            logger.LogError("Database file not found at {DatabasePath}. Run the pipeline first.", connectionFactory.DatabasePath);
            return HealthCheckResult.Unhealthy("Database not available.");
        }

        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
            if (!await DuckDbConnectionFactory.ModelReadyAsync(connection, cancellationToken))
                return HealthCheckResult.Unhealthy("Model run incomplete.");

            await using var command = connection.CreateCommand();
            // EXISTS can stop after one row, even on the large recommendation tables.
            command.CommandText = """
                SELECT EXISTS (SELECT 1 FROM gold.customers)
                   AND EXISTS (SELECT 1 FROM gold.customer_categories)
                   AND EXISTS (SELECT 1 FROM gold.category_popularity)
                   AND EXISTS (SELECT 1 FROM gold.category_top_products)
                   AND EXISTS (SELECT 1 FROM gold.top_products)
                   AND EXISTS (SELECT 1 FROM gold.example_customers)
                   AND EXISTS (SELECT 1 FROM gold.model_recommendations)
                   AND EXISTS (SELECT 1 FROM gold.model_product_recommendations)
                   AND EXISTS (SELECT 1 FROM gold.model_evaluation WHERE split = 'test' AND chosen AND level = 'category' AND k = 5)
                   AND EXISTS (SELECT 1 FROM gold.model_evaluation WHERE split = 'test' AND chosen AND level = 'product' AND k = 12)
                """;
            return Convert.ToBoolean(await command.ExecuteScalarAsync(cancellationToken))
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("Gold tables are empty.");
        }
        catch (Exception exception)
        {
            // Details stay in the server log; the response only shows the health status.
            logger.LogError(exception, "Database health check failed for {DatabasePath}.", connectionFactory.DatabasePath);
            return HealthCheckResult.Unhealthy("Database not available.");
        }
    }
}
