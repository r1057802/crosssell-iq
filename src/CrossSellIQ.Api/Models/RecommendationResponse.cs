namespace CrossSellIQ.Api.Models;

/// <summary>One of the most bought products of the last 7 days inside a recommended product type.</summary>
public sealed record ProductRecommendation(string ProductCode, string Name, string Type, double Score);

/// <summary>A recommended product type, with the most bought products of that type as examples.</summary>
public sealed record Recommendation(string Category, double Score, string Reason, IReadOnlyList<ProductRecommendation> Products);

/// <summary>A recommended product (product_code: all colours of one item), ranked for this customer or by popularity.</summary>
public sealed record RecommendedProduct(int Rank, string ProductCode, string Name, string Type, double Score, string Reason);

/// <summary>
/// Response of GET /api/recommendations/{customerId}: what the customer is likely to buy in the next 7 days, at two
/// levels. Recommendations are product types; Products are individual products. Mode is "baseline" or
/// "personalized": the method that produced the recommendations. Message is only set for special cases, such as a
/// customer without purchases in a recommendable product type.
/// </summary>
public sealed record RecommendationResponse(
    string CustomerId,
    IReadOnlyList<Recommendation> Recommendations,
    IReadOnlyList<RecommendedProduct> Products,
    IReadOnlyList<string> PurchasedCategories,
    string? Message,
    string Mode);
