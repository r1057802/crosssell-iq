using System.Data.Common;
using CrossSellIQ.Api.Models;
using CrossSellIQ.Api.Repositories;

namespace CrossSellIQ.Api.Tests;

/// <summary>In-memory Gold data, so the tests run without the DuckDB file (for example in GitHub Actions).</summary>
public sealed class FakeRecommendationRepository : IRecommendationRepository
{
    public const string CustomerWithHistory = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    public const string CustomerWithoutHistory = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    public const string CustomerWithoutModelProducts = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
    public const string UnknownCustomer = "dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd";

    // Product types, deliberately not sorted by score, so the tests prove that the service sorts.
    public static readonly IReadOnlyList<CategoryPopularity> Categories =
    [
        new("Sneakers", 0.25),
        new("Sweater", 1.0),
        new("Bag", 0.45),
        new("Belt", 0.01),
        new("Trousers", 0.85),
        new("Bikini top", 0.45),
    ];

    // Deliberately not sorted by rank, so the tests prove that the service sorts. Product codes keep their leading zero.
    public static readonly IReadOnlyList<TopProduct> TopProducts =
    [
        new("Sneakers", "0901330", "Zola sneaker", "Sneakers", 1.0, 1),
        new("Sneakers", "0898886", "Joyce sneaker", "Sneakers", 0.8, 3),
        new("Sneakers", "0916256", "Patsy sneaker", "Sneakers", 0.9, 2),
        new("Trousers", "0706016", "Jade HW Skinny", "Trousers", 1.0, 1),
        new("Sweater", "0372860", "Basic knit", "Sweater", 1.0, 1),
    ];

    public static readonly IReadOnlyList<OverallTopProduct> OverallTopProducts =
    [
        new("0706016", "Jade HW Skinny", "Trousers", 0.7, 2),
        new("0372860", "Basic knit", "Sweater", 1.0, 1),
        new("0901330", "Zola sneaker", "Sneakers", 0.5, 3),
    ];

    // The model ranks differently from popularity, so the tests can tell the two modes apart. "Sweater" was
    // already bought by CustomerWithHistory and is still recommended: repeat purchases count.
    public static readonly IReadOnlyList<ModelRecommendation> ModelRecommendations =
    [
        new("Bikini top", 1, 0.91, "similar_customers"),
        new("Sweater", 2, 0.85, "bought_before"),
        new("Sneakers", 3, 0.74, "seasonal"),
        new("Trousers", 4, 0.66, "fits_profile"),
        new("Belt", 5, 0.40, "unknown_reason"),
    ];

    // Deliberately not sorted by rank.
    public static readonly IReadOnlyList<ModelProductRecommendation> ModelProducts =
    [
        new("0222222", "Bikini top Lima", "Bikini top", 2, 0.80, "popular_in_age_group"),
        new("0372860", "Basic knit", "Sweater", 1, 0.95, "bought_before"),
        new("0333333", "New sneaker", "Sneakers", 3, 0.60, "new_product"),
    ];

    public static readonly IReadOnlyList<ModelEvaluation> Evaluation =
    [
        new("test", new DateOnly(2020, 9, 16), "category", "baseline", 5, 63000, 0.20, 0.47, 0.68, 0.31, false),
        new("test", new DateOnly(2020, 9, 16), "category", "ensemble", 5, 63000, 0.25, 0.55, 0.74, 0.40, true),
    ];

    private static readonly Dictionary<string, string[]> PurchasedByCustomer = new()
    {
        [CustomerWithHistory] = ["Sweater", "Bag"],
        [CustomerWithoutHistory] = [],
        [CustomerWithoutModelProducts] = ["Sweater"],
    };

    public Task<bool> CustomerExistsAsync(string customerId, CancellationToken cancellationToken = default)
        => Task.FromResult(PurchasedByCustomer.ContainsKey(customerId));

    public Task<IReadOnlyList<CategoryPopularity>> GetCategoryPopularityAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Categories);

    public Task<IReadOnlyList<string>> GetPurchasedCategoriesAsync(string customerId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>(PurchasedByCustomer.GetValueOrDefault(customerId, []));

    public Task<IReadOnlyList<TopProduct>> GetTopProductsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(TopProducts);

    public Task<IReadOnlyList<OverallTopProduct>> GetOverallTopProductsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(OverallTopProducts);

    // CustomerWithHistory has both model results, CustomerWithoutModelProducts only product types, and
    // CustomerWithoutHistory none: they test the fallbacks to the baseline.
    public Task<IReadOnlyList<ModelRecommendation>> GetModelRecommendationsAsync(string customerId, CancellationToken cancellationToken = default)
        => Task.FromResult(customerId is CustomerWithHistory or CustomerWithoutModelProducts
            ? ModelRecommendations : (IReadOnlyList<ModelRecommendation>)[]);

    public Task<IReadOnlyList<ModelProductRecommendation>> GetModelProductRecommendationsAsync(
        string customerId, CancellationToken cancellationToken = default)
        => Task.FromResult(customerId == CustomerWithHistory ? ModelProducts : (IReadOnlyList<ModelProductRecommendation>)[]);

    public Task<IReadOnlyList<ModelEvaluation>> GetModelEvaluationAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Evaluation);

    public Task<IReadOnlyList<ExampleCustomer>> GetExampleCustomersAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ExampleCustomer>>(
        [
            new(CustomerWithoutHistory, 0),
            new(CustomerWithHistory, 2),
        ]);
}

/// <summary>Simulates an unreachable database.</summary>
public sealed class UnavailableRecommendationRepository : IRecommendationRepository
{
    private sealed class FakeDatabaseException() : DbException("Database file is locked.");

    public Task<bool> CustomerExistsAsync(string customerId, CancellationToken cancellationToken = default)
        => throw new FakeDatabaseException();

    public Task<IReadOnlyList<CategoryPopularity>> GetCategoryPopularityAsync(CancellationToken cancellationToken = default)
        => throw new FakeDatabaseException();

    public Task<IReadOnlyList<string>> GetPurchasedCategoriesAsync(string customerId, CancellationToken cancellationToken = default)
        => throw new FakeDatabaseException();

    public Task<IReadOnlyList<TopProduct>> GetTopProductsAsync(CancellationToken cancellationToken = default)
        => throw new FakeDatabaseException();

    public Task<IReadOnlyList<ModelRecommendation>> GetModelRecommendationsAsync(string customerId, CancellationToken cancellationToken = default)
        => throw new FakeDatabaseException();

    public Task<IReadOnlyList<OverallTopProduct>> GetOverallTopProductsAsync(CancellationToken cancellationToken = default)
        => throw new FakeDatabaseException();

    public Task<IReadOnlyList<ModelProductRecommendation>> GetModelProductRecommendationsAsync(
        string customerId, CancellationToken cancellationToken = default)
        => throw new FakeDatabaseException();

    public Task<IReadOnlyList<ModelEvaluation>> GetModelEvaluationAsync(CancellationToken cancellationToken = default)
        => throw new FakeDatabaseException();

    public Task<IReadOnlyList<ExampleCustomer>> GetExampleCustomersAsync(CancellationToken cancellationToken = default)
        => throw new FakeDatabaseException();
}
