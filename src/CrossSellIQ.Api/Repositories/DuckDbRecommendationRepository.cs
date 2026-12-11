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

    public async Task<IReadOnlyList<ExampleCustomer>> GetExampleCustomersAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT customer_id, purchased_category_count
            FROM gold.example_customers
            ORDER BY purchased_category_count, customer_id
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
