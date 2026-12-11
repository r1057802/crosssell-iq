namespace CrossSellIQ.Api.Models;

/// <summary>A row of gold.top_products: one of the most bought products of the last 7 days.</summary>
public sealed record OverallTopProduct(string ProductCode, string Name, string Type, double Score, long Rank);
