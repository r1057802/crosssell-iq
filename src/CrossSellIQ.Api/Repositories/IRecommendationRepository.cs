using CrossSellIQ.Api.Models;

namespace CrossSellIQ.Api.Repositories;

/// <summary>
/// Read access to the Gold tables. Services depend on this interface, so another database
/// (for example PostgreSQL) or a fake for tests can replace the DuckDB implementation.
/// </summary>
public interface IRecommendationRepository
{
    Task<bool> CustomerExistsAsync(string customerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CategoryPopularity>> GetCategoryPopularityAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>> GetPurchasedCategoriesAsync(string customerId, CancellationToken cancellationToken = default);

    /// <summary>The most bought products of the last 7 days per product type (gold.category_top_products).</summary>
    Task<IReadOnlyList<TopProduct>> GetTopProductsAsync(CancellationToken cancellationToken = default);

    /// <summary>The most bought products of the last 7 days over all product types (gold.top_products).</summary>
    Task<IReadOnlyList<OverallTopProduct>> GetOverallTopProductsAsync(CancellationToken cancellationToken = default);

    /// <summary>The customer's personalized top product types, ordered by rank; empty when the model has none.</summary>
    Task<IReadOnlyList<ModelRecommendation>> GetModelRecommendationsAsync(string customerId, CancellationToken cancellationToken = default);

    /// <summary>The customer's personalized top products, ordered by rank; empty when the model has none.</summary>
    Task<IReadOnlyList<ModelProductRecommendation>> GetModelProductRecommendationsAsync(string customerId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModelEvaluation>> GetModelEvaluationAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExampleCustomer>> GetExampleCustomersAsync(CancellationToken cancellationToken = default);
}
