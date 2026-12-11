using System.Text.RegularExpressions;
using CrossSellIQ.Api.Models;
using CrossSellIQ.Api.Repositories;

namespace CrossSellIQ.Api.Services;

public enum RecommendationStatus
{
    Success,
    InvalidCustomerId,
    InvalidLimit,
    CustomerNotFound,
}

public sealed record RecommendationResult(RecommendationStatus Status, RecommendationResponse? Response = null);

/// <summary>
/// What a customer is likely to buy in the next 7 days, at two levels: product types and products. Repeat purchases
/// count, so a type or product the customer bought before can be recommended.
/// Baseline: the product types and products most customers bought in the last 7 days, the same for everyone.
/// Scores show popularity and are not purchase probabilities.
/// </summary>
public sealed partial class RecommendationService(IRecommendationRepository repository)
{
    public const int DefaultLimit = 5;
    public const int MaxLimit = 20;

    public const string BaselineReason = "Bought by many customers in the last 7 days";
    public const string NoRecommendableHistoryMessage =
        "This customer has no purchases in a recommendable product type yet, so only popularity is used.";

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex CustomerIdPattern();

    /// <summary>Trims and lowercases the ID; returns null when it is not a 64-character hexadecimal hash.</summary>
    public static string? NormalizeCustomerId(string? customerId)
    {
        var normalized = customerId?.Trim().ToLowerInvariant();
        return normalized is not null && CustomerIdPattern().IsMatch(normalized) ? normalized : null;
    }

    public async Task<RecommendationResult> GetRecommendationsAsync(
        string? customerId, int limit = DefaultLimit, CancellationToken cancellationToken = default)
    {
        var normalizedId = NormalizeCustomerId(customerId);
        if (normalizedId is null)
        {
            return new RecommendationResult(RecommendationStatus.InvalidCustomerId);
        }
        if (limit is < 1 or > MaxLimit)
        {
            return new RecommendationResult(RecommendationStatus.InvalidLimit);
        }
        if (!await repository.CustomerExistsAsync(normalizedId, cancellationToken))
        {
            return new RecommendationResult(RecommendationStatus.CustomerNotFound);
        }

        var purchased = await repository.GetPurchasedCategoriesAsync(normalizedId, cancellationToken);
        var productsByCategory = (await repository.GetTopProductsAsync(cancellationToken))
            .ToLookup(product => product.Category, StringComparer.Ordinal);

        var baseline = await BaselineAsync(normalizedId, purchased, productsByCategory, limit, cancellationToken);
        return new RecommendationResult(RecommendationStatus.Success, baseline);
    }

    private async Task<RecommendationResponse> BaselineAsync(
        string customerId, IReadOnlyList<string> purchased, ILookup<string, TopProduct> productsByCategory, int limit,
        CancellationToken cancellationToken)
    {
        // The product types most customers bought in the last 7 days, whether or not this customer bought them.
        var popularity = await repository.GetCategoryPopularityAsync(cancellationToken);
        var categories = popularity
            .OrderByDescending(category => category.PopularityScore)
            .ThenBy(category => category.Category, StringComparer.Ordinal)
            .Take(limit)
            .Select(category => new Recommendation(
                category.Category,
                Math.Round(category.PopularityScore, 4),
                BaselineReason,
                ToProducts(productsByCategory[category.Category])))
            .ToList();

        var message = purchased.Count == 0 ? NoRecommendableHistoryMessage : null;
        return new RecommendationResponse(
            customerId, categories, await BaselineProductsAsync(cancellationToken), purchased, message);
    }

    private async Task<List<RecommendedProduct>> BaselineProductsAsync(CancellationToken cancellationToken) =>
        (await repository.GetOverallTopProductsAsync(cancellationToken))
            .OrderBy(product => product.Rank)
            .Select(product => new RecommendedProduct(
                (int)product.Rank, product.ProductCode, product.Name, product.Type, Math.Round(product.Score, 4), BaselineReason))
            .ToList();

    private static List<ProductRecommendation> ToProducts(IEnumerable<TopProduct> products) =>
        products
            .OrderBy(product => product.Rank)
            .Select(product => new ProductRecommendation(product.ProductCode, product.Name, product.Type, Math.Round(product.Score, 4)))
            .ToList();

    public Task<IReadOnlyList<ExampleCustomer>> GetExampleCustomersAsync(CancellationToken cancellationToken = default)
        => repository.GetExampleCustomersAsync(cancellationToken);
}
