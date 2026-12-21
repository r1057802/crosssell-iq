using System.Text.RegularExpressions;
using CrossSellIQ.Api.Models;
using CrossSellIQ.Api.Repositories;

namespace CrossSellIQ.Api.Services;

public enum RecommendationStatus
{
    Success,
    InvalidCustomerId,
    InvalidLimit,
    InvalidMode,
    CustomerNotFound,
    PredictionUnavailable,
}

public sealed record RecommendationResult(RecommendationStatus Status, RecommendationResponse? Response = null);

/// <summary>
/// What a customer is likely to buy in the next 7 days, at two levels: product types and products. Repeat purchases
/// count, so a type or product the customer bought before can be recommended.
/// Baseline: the product types and products most customers bought in the last 7 days, the same for everyone.
/// Personalized: the product types and products the models rank highest for this customer.
/// Scores are ranking scores, not purchase probabilities.
/// </summary>
public sealed partial class RecommendationService(IRecommendationRepository repository)
{
    public const int DefaultLimit = 5;
    public const int MaxLimit = 20;
    public const string BaselineMode = "baseline";
    public const string PersonalizedMode = "personalized";

    public const string BaselineReason = "Bought by many customers in the last 7 days";
    public const string NoRecommendableHistoryMessage =
        "This customer has no purchases in a recommendable product type yet, so only popularity is used.";
    public const string NoPersonalizedMessage =
        "The model has no personalized recommendations for this customer, so the baseline is shown.";

    /// <summary>The models' reason codes (column reason in the model tables) as text for the user.</summary>
    public static readonly IReadOnlyDictionary<string, string> ReasonTexts = new Dictionary<string, string>
    {
        ["bought_before"] = "This customer bought it before, and repeat purchases are common",
        ["popular_now"] = BaselineReason,
        ["seasonal"] = "Often bought at this time of year",
        ["similar_customers"] = "Customers who buy the same product types often buy this one",
        ["fits_profile"] = "Fits this customer's profile: departments, age, and price level",
        ["new_product"] = "New in the assortment",
        ["popular_in_age_group"] = "Bought by many customers of the same age group in the last 7 days",
        ["favourite_type"] = "Belongs to a product type this customer buys often",
    };

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex CustomerIdPattern();

    /// <summary>Trims and lowercases the ID; returns null when it is not a 64-character hexadecimal hash.</summary>
    public static string? NormalizeCustomerId(string? customerId)
    {
        var normalized = customerId?.Trim().ToLowerInvariant();
        return normalized is not null && CustomerIdPattern().IsMatch(normalized) ? normalized : null;
    }

    public async Task<RecommendationResult> GetRecommendationsAsync(
        string? customerId, int limit = DefaultLimit, string mode = BaselineMode,
        bool requirePrediction = false, CancellationToken cancellationToken = default)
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
        var normalizedMode = mode?.Trim().ToLowerInvariant();
        if (normalizedMode is not (BaselineMode or PersonalizedMode))
        {
            return new RecommendationResult(RecommendationStatus.InvalidMode);
        }
        if (!await repository.CustomerExistsAsync(normalizedId, cancellationToken))
        {
            return new RecommendationResult(RecommendationStatus.CustomerNotFound);
        }

        var purchased = await repository.GetPurchasedCategoriesAsync(normalizedId, cancellationToken);
        var productsByCategory = (await repository.GetTopProductsAsync(cancellationToken))
            .ToLookup(product => product.Category, StringComparer.Ordinal);

        if (normalizedMode == PersonalizedMode || requirePrediction)
        {
            var modelCategories = await repository.GetModelRecommendationsAsync(normalizedId, cancellationToken);
            var modelProducts = modelCategories.Count > 0
                ? await repository.GetModelProductRecommendationsAsync(normalizedId, cancellationToken)
                : [];
            if (requirePrediction && modelProducts.Count == 0)
            {
                return new RecommendationResult(RecommendationStatus.PredictionUnavailable);
            }
            if (normalizedMode == PersonalizedMode && modelCategories.Count > 0)
            {
                var products = modelProducts.Count > 0
                    ? modelProducts.OrderBy(p => p.Rank)
                        .Select(p => new RecommendedProduct(
                            p.Rank, p.ProductCode, p.Name, p.Type, Math.Round(p.Score, 4), ReasonText(p.Reason)))
                        .ToList()
                    : await BaselineProductsAsync(cancellationToken);
                var categories = modelCategories
                    .OrderBy(r => r.Rank)
                    .Take(limit)
                    .Select(r => new Recommendation(
                        r.Category, Math.Round(r.Score, 4), ReasonText(r.Reason), ToProducts(productsByCategory[r.Category])))
                    .ToList();
                return new RecommendationResult(
                    RecommendationStatus.Success,
                    new RecommendationResponse(normalizedId, categories, products, purchased, null, PersonalizedMode));
            }
        }

        var baseline = await BaselineAsync(normalizedId, purchased, productsByCategory, limit, cancellationToken);
        if (normalizedMode == PersonalizedMode && purchased.Count > 0)
        {
            baseline = baseline with { Message = NoPersonalizedMessage };
        }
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
            customerId, categories, await BaselineProductsAsync(cancellationToken), purchased, message, BaselineMode);
    }

    private async Task<List<RecommendedProduct>> BaselineProductsAsync(CancellationToken cancellationToken) =>
        (await repository.GetOverallTopProductsAsync(cancellationToken))
            .OrderBy(product => product.Rank)
            .Select(product => new RecommendedProduct(
                (int)product.Rank, product.ProductCode, product.Name, product.Type, Math.Round(product.Score, 4), BaselineReason))
            .ToList();

    private static string ReasonText(string reason) => ReasonTexts.GetValueOrDefault(reason, BaselineReason);

    private static List<ProductRecommendation> ToProducts(IEnumerable<TopProduct> products) =>
        products
            .OrderBy(product => product.Rank)
            .Select(product => new ProductRecommendation(product.ProductCode, product.Name, product.Type, Math.Round(product.Score, 4)))
            .ToList();

    public Task<IReadOnlyList<ExampleCustomer>> GetExampleCustomersAsync(CancellationToken cancellationToken = default)
        => repository.GetExampleCustomersAsync(cancellationToken);

    public Task<IReadOnlyList<ModelEvaluation>> GetModelEvaluationAsync(CancellationToken cancellationToken = default)
        => repository.GetModelEvaluationAsync(cancellationToken);
}
