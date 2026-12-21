using System.Text.Json;
using CrossSellIQ.Api.Models;

namespace CrossSellIQ.Api.Services;

/// <summary>
/// The functions the agent may call. They only return data from the CrossSellIQ API (through
/// RecommendationService), so the agent cannot invent recommendations, scores, or reasons.
/// </summary>
public sealed class AgentTools(RecommendationService service)
{
    public const string GetRecommendations = "get_customer_recommendations";
    public const string FilterRecommendations = "filter_recommendations";
    public const string ExplainRecommendation = "explain_recommendation";
    public const string GetModelEvaluation = "get_model_evaluation";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public sealed record ToolResult(string Content, bool IsError);

    public async Task<ToolResult> ExecuteAsync(string name, JsonElement input, CancellationToken cancellationToken)
    {
        try
        {
            return name switch
            {
                GetRecommendations => await GetRecommendationsAsync(input, cancellationToken),
                FilterRecommendations => await FilterAsync(input, cancellationToken),
                ExplainRecommendation => await ExplainAsync(input, cancellationToken),
                GetModelEvaluation => await EvaluationAsync(cancellationToken),
                _ => Error($"Unknown tool '{name}'."),
            };
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or JsonException)
        {
            return Error(exception.Message);
        }
    }

    private async Task<ToolResult> GetRecommendationsAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var (response, error) = await FetchAsync(
            RequiredString(input, "customer_id"), OptionalString(input, "mode"), OptionalInt(input, "limit") ?? RecommendationService.DefaultLimit,
            cancellationToken);
        return error ?? Ok(response!);
    }

    private async Task<ToolResult> FilterAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var (response, error) = await FetchAsync(
            RequiredString(input, "customer_id"), OptionalString(input, "mode"), RecommendationService.MaxLimit, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        var categories = input.TryGetProperty("categories", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(c => c.GetString() ?? "").Where(c => c.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : null;
        var minScore = input.TryGetProperty("min_score", out var min) && min.ValueKind == JsonValueKind.Number ? min.GetDouble() : (double?)null;
        if (minScore is < 0 or > 1)
            return Error("The minimum score must be between 0 and 1.");
        var maxResults = OptionalInt(input, "max_results");

        IEnumerable<Recommendation> filtered = response!.Recommendations;
        IEnumerable<RecommendedProduct> products = response.Products;
        if (categories is { Count: > 0 })
        {
            filtered = filtered.Where(r => categories.Contains(r.Category));
            products = products.Where(p => categories.Contains(p.Type));
        }
        if (minScore is not null)
        {
            filtered = filtered.Where(r => r.Score >= minScore);
            products = products.Where(p => p.Score >= minScore);
        }
        if (maxResults is not null)
        {
            var max = Math.Clamp(maxResults.Value, 1, RecommendationService.MaxLimit);
            filtered = filtered.Take(max);
            products = products.Take(max);
        }

        var result = response with { Recommendations = filtered.ToList(), Products = products.ToList() };
        return Ok(new
        {
            result,
            note = response.Mode == RecommendationService.PersonalizedMode
                ? "The personalized models store at most 5 product types and 12 products per customer; filters apply to those."
                : null,
        });
    }

    private async Task<ToolResult> ExplainAsync(JsonElement input, CancellationToken cancellationToken)
    {
        var customerId = RequiredString(input, "customer_id");
        var category = OptionalString(input, "category");
        var productCode = OptionalString(input, "product_code");
        if (string.IsNullOrWhiteSpace(category) && string.IsNullOrWhiteSpace(productCode))
        {
            throw new ArgumentException("Give a 'category' (product type) or a 'product_code'.");
        }

        var (personalized, error) = await FetchAsync(customerId, RecommendationService.PersonalizedMode, RecommendationService.MaxLimit, cancellationToken);
        if (error is not null)
        {
            return error;
        }
        var (baseline, _) = await FetchAsync(customerId, RecommendationService.BaselineMode, RecommendationService.MaxLimit, cancellationToken);

        if (!string.IsNullOrWhiteSpace(productCode))
        {
            RecommendedProduct? FindProduct(RecommendationResponse? response) =>
                response?.Products.FirstOrDefault(p => string.Equals(p.ProductCode, productCode.Trim(), StringComparison.OrdinalIgnoreCase));
            var model = FindProduct(personalized);
            var popular = FindProduct(baseline);
            return Ok(new
            {
                customerId,
                productCode = model?.ProductCode ?? popular?.ProductCode,
                personalized = model is null ? null : new { model.Rank, model.Name, model.Type, model.Score, model.Reason, mode = personalized!.Mode },
                baseline = popular is null ? null : new { popular.Rank, popularityScore = popular.Score },
                note = model is null ? "This product is not in the customer's personalized top products." : null,
            });
        }

        int? Rank(RecommendationResponse? response) =>
            response?.Recommendations.Select((r, i) => (r, i)).Where(x => string.Equals(x.r.Category, category, StringComparison.OrdinalIgnoreCase))
                .Select(x => (int?)x.i + 1).FirstOrDefault();
        Recommendation? Find(RecommendationResponse? response) =>
            response?.Recommendations.FirstOrDefault(r => string.Equals(r.Category, category, StringComparison.OrdinalIgnoreCase));

        return Ok(new
        {
            customerId,
            category = Find(personalized)?.Category ?? Find(baseline)?.Category,
            boughtBefore = personalized!.PurchasedCategories.Contains(category!, StringComparer.OrdinalIgnoreCase),
            personalized = Find(personalized) is { } found
                ? new { rank = Rank(personalized), found.Score, found.Reason, mode = personalized.Mode }
                : null,
            baseline = Find(baseline) is { } b ? new { rank = Rank(baseline), popularityScore = b.Score } : null,
            note = Find(personalized) is null
                ? "This product type is not in the customer's personalized top recommendations."
                : null,
        });
    }

    private async Task<ToolResult> EvaluationAsync(CancellationToken cancellationToken)
    {
        var rows = await service.GetModelEvaluationAsync(cancellationToken);
        return Ok(rows.Where(r => r.Split == "test"));
    }

    private async Task<(RecommendationResponse? Response, ToolResult? Error)> FetchAsync(
        string customerId, string? mode, int limit, CancellationToken cancellationToken)
    {
        var result = await service.GetRecommendationsAsync(
            customerId, Math.Clamp(limit, 1, RecommendationService.MaxLimit), mode ?? RecommendationService.PersonalizedMode,
            cancellationToken: cancellationToken);
        return result.Status switch
        {
            RecommendationStatus.Success => (result.Response, null),
            RecommendationStatus.InvalidCustomerId => (null, Error("The customer ID must be a 64-character hexadecimal hash.")),
            RecommendationStatus.CustomerNotFound => (null, Error("No customer with this ID exists in the dataset.")),
            RecommendationStatus.InvalidMode => (null, Error("The mode must be 'baseline' or 'personalized'.")),
            _ => (null, Error("The request is invalid.")),
        };
    }

    private static string RequiredString(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : throw new ArgumentException($"'{name}' is required.");

    private static string? OptionalString(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? OptionalInt(JsonElement input, string name) =>
        input.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static ToolResult Ok(object value) => new(JsonSerializer.Serialize(value, JsonOptions), false);

    private static ToolResult Error(string message) => new(message, true);
}
