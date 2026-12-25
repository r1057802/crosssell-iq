using CrossSellIQ.Api.Data;
using CrossSellIQ.Api.Models;
using DuckDB.NET.Data;

namespace CrossSellIQ.Api.Repositories;

public sealed class DuckDbRecommendationRepository(DuckDbConnectionFactory connectionFactory) : IRecommendationRepository
{
    public async Task<bool> CustomerExistsAsync(string customerId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM gold.customers WHERE customer_id = $customer_id";
        command.Parameters.Add(new DuckDBParameter("customer_id", customerId));

        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken)) > 0;
    }

    public async Task<IReadOnlyList<CategoryPopularity>> GetCategoryPopularityAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT category, popularity_score
            FROM gold.category_popularity
            ORDER BY popularity_score DESC, category
            """;

        var categories = new List<CategoryPopularity>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            categories.Add(new CategoryPopularity(reader.GetString(0), reader.GetDouble(1)));
        }
        return categories;
    }

    public async Task<IReadOnlyList<string>> GetPurchasedCategoriesAsync(string customerId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT category
            FROM gold.customer_categories
            WHERE customer_id = $customer_id
            ORDER BY category
            """;
        command.Parameters.Add(new DuckDBParameter("customer_id", customerId));

        var categories = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            categories.Add(reader.GetString(0));
        }
        return categories;
    }

    // The table is small (at most 5 products per category), so all rows are read at once.
    public async Task<IReadOnlyList<TopProduct>> GetTopProductsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT category, product_code, product_name, product_type, product_score, product_rank
            FROM gold.category_top_products
            ORDER BY category, product_rank
            """;

        var products = new List<TopProduct>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            products.Add(new TopProduct(
                reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetDouble(4), reader.GetInt64(5)));
        }
        return products;
    }

    public async Task<IReadOnlyList<OverallTopProduct>> GetOverallTopProductsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT product_code, product_name, category, product_score, product_rank
            FROM gold.top_products
            ORDER BY product_rank
            """;

        var products = new List<OverallTopProduct>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            products.Add(new OverallTopProduct(
                reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetDouble(3), reader.GetInt64(4)));
        }
        return products;
    }

    // The model tables come from ml/score.py and ml/train.py, which run after the pipeline. When they do not
    // exist yet, the API behaves as if the model has no result, so the baseline keeps working.
    private static async Task<bool> ModelTableReadyAsync(DuckDBConnection connection, string table, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        if (!await DuckDbConnectionFactory.ModelReadyAsync(connection, cancellationToken)) return false;
        command.CommandText = "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'gold' AND table_name = $table";
        command.Parameters.Add(new DuckDBParameter("table", table));
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken)) > 0;
    }

    public async Task<IReadOnlyList<ModelRecommendation>> GetModelRecommendationsAsync(string customerId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        if (!await ModelTableReadyAsync(connection, "model_recommendations", cancellationToken))
        {
            return [];
        }
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT category, recommendation_rank, score, reason
            FROM gold.model_recommendations
            WHERE customer_id = $customer_id
            ORDER BY recommendation_rank
            """;
        command.Parameters.Add(new DuckDBParameter("customer_id", customerId));

        var recommendations = new List<ModelRecommendation>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            recommendations.Add(new ModelRecommendation(
                reader.GetString(0), reader.GetInt32(1), reader.GetDouble(2), reader.GetString(3)));
        }
        return recommendations;
    }

    public async Task<IReadOnlyList<ModelProductRecommendation>> GetModelProductRecommendationsAsync(
        string customerId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        if (!await ModelTableReadyAsync(connection, "model_product_recommendations", cancellationToken))
        {
            return [];
        }
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT product_code, product_name, category, recommendation_rank, score, reason
            FROM gold.model_product_recommendations
            WHERE customer_id = $customer_id
            ORDER BY recommendation_rank
            """;
        command.Parameters.Add(new DuckDBParameter("customer_id", customerId));

        var products = new List<ModelProductRecommendation>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            products.Add(new ModelProductRecommendation(
                reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetDouble(4), reader.GetString(5)));
        }
        return products;
    }

    public async Task<IReadOnlyList<ModelEvaluation>> GetModelEvaluationAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        if (!await ModelTableReadyAsync(connection, "model_evaluation", cancellationToken))
        {
            return [];
        }
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT split, reference_date, level, model, k, customers, precision_at_k, recall_at_k, hit_rate_at_k, map_at_k, chosen
            FROM gold.model_evaluation
            WHERE chosen OR model IN ('baseline', 'logreg', 'boosting')
            ORDER BY level, split, k, model
            """;

        var rows = new List<ModelEvaluation>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new ModelEvaluation(
                reader.GetString(0),
                DateOnly.FromDateTime(reader.GetDateTime(1)),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetInt32(4),
                reader.GetInt64(5),
                reader.IsDBNull(6) ? null : reader.GetDouble(6),
                reader.IsDBNull(7) ? null : reader.GetDouble(7),
                reader.GetDouble(8),
                reader.IsDBNull(9) ? null : reader.GetDouble(9),
                reader.GetBoolean(10)));
        }
        return rows;
    }

    public async Task<IReadOnlyList<ExampleCustomer>> GetExampleCustomersAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        if (!await ModelTableReadyAsync(connection, "model_recommendations", cancellationToken)
            || !await ModelTableReadyAsync(connection, "model_product_recommendations", cancellationToken))
        {
            return [];
        }

        // A semi join keeps one row per example even when both rankings contain many items.
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT e.customer_id, e.purchased_category_count
            FROM gold.example_customers e
            SEMI JOIN gold.model_recommendations USING (customer_id)
            SEMI JOIN gold.model_product_recommendations USING (customer_id)
            ORDER BY e.purchased_category_count, e.customer_id
            """;

        var customers = new List<ExampleCustomer>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            customers.Add(new ExampleCustomer(reader.GetString(0), reader.GetInt64(1)));
        }
        return customers;
    }
}
