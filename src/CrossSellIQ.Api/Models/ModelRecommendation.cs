namespace CrossSellIQ.Api.Models;

/// <summary>A row of gold.model_recommendations: one of the customer's top product types for the next 7 days.</summary>
public sealed record ModelRecommendation(string Category, int Rank, double Score, string Reason);

/// <summary>A row of gold.model_product_recommendations: one of the customer's top products for the next 7 days.</summary>
public sealed record ModelProductRecommendation(string ProductCode, string Name, string Type, int Rank, double Score, string Reason);

/// <summary>A row of gold.model_evaluation: one metric of one model on one split and level.</summary>
public sealed record ModelEvaluation(
    string Split,
    DateOnly ReferenceDate,
    string Level,
    string Model,
    int K,
    long Customers,
    double? PrecisionAtK,
    double? RecallAtK,
    double HitRateAtK,
    double? MapAtK,
    bool Chosen);
