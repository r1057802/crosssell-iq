using System.Text.Json;
using CrossSellIQ.Api.Models;

namespace CrossSellIQ.Api.Services;

/// <summary>Only server-side function results supply recommendation names, scores and reasons.</summary>
internal static class AgentAnswer
{
    public static string Format(string name, AgentTools.ToolResult result, bool dutch)
    {
        string Label(string en, string nl) => dutch ? nl : en;
        if (result.IsError)
        {
            return result.Content == "No customer with this ID exists in the dataset."
                ? Label("Unknown customer.", "Onbekende klant.")
                : Label("Could not apply this request.", "Deze vraag kon niet worden verwerkt.");
        }

        using var document = JsonDocument.Parse(result.Content);
        var data = document.RootElement;
        var lines = new List<string>();
        var empty = Label("No matching data.", "Geen overeenkomende gegevens.");
        if (name == AgentTools.GetModelEvaluation)
        {
            var rows = data.Deserialize<ModelEvaluation[]>(JsonSerializerOptions.Web)!;
            foreach (var row in rows.Where(r => (r.Chosen || r.Model == "baseline") && r.MapAtK.HasValue))
            {
                lines.Add($"{row.Level} ({row.Model}) MAP@{row.K} = {row.MapAtK:F4}, " +
                    $"precision = {row.PrecisionAtK:F4}, recall = {row.RecallAtK:F4}, hit rate = {row.HitRateAtK:F4}");
            }
            return lines.Count == 0 ? empty : string.Join("\n", lines);
        }

        if (name == AgentTools.ExplainRecommendation)
        {
            var item = data.TryGetProperty("category", out var category) ? category : data.GetProperty("productCode");
            if (data.GetProperty("personalized") is { ValueKind: JsonValueKind.Object } model)
            {
                lines.Add($"{item} ({model.GetProperty("mode")}) #{model.GetProperty("rank")} " +
                    $"({model.GetProperty("score").GetDouble():F4})\n{model.GetProperty("reason")}");
            }
            if (data.GetProperty("baseline") is { ValueKind: JsonValueKind.Object } baseline)
            {
                lines.Add($"{item} (baseline) #{baseline.GetProperty("rank")} " +
                    $"({baseline.GetProperty("popularityScore").GetDouble():F4})");
            }
            if (data.TryGetProperty("boughtBefore", out var bought) && bought.GetBoolean())
            {
                lines.Add(Label("Purchased before.", "Eerder gekocht."));
            }
        }
        else
        {
            var body = name == AgentTools.FilterRecommendations ? data.GetProperty("result") : data;
            var response = body.Deserialize<RecommendationResponse>(JsonSerializerOptions.Web)!;
            if (response.Message is not null) lines.Add(response.Message);
            if (response.Recommendations.Count + response.Products.Count > 0) lines.Add(response.Mode);
            foreach (var type in response.Recommendations)
                lines.Add($"{type.Category} ({type.Score:F4})");
            foreach (var product in response.Products)
                lines.Add($"{product.Name} [{product.ProductCode}] · {product.Type} ({product.Score:F4})");
        }
        if (lines.Count == 0) return empty;
        lines.Add(Label("Scores indicate rank or popularity, not purchase probability.",
            "Scores geven rangorde of populariteit aan, geen aankoopkans."));
        return string.Join("\n", lines);
    }
}
