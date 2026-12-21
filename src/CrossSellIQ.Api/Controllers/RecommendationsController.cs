using CrossSellIQ.Api.Models;
using CrossSellIQ.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CrossSellIQ.Api.Controllers;

[ApiController]
[Route("api")]
[Produces("application/json")]
public sealed class RecommendationsController(RecommendationService service) : ControllerBase
{
    /// <summary>
    /// What the customer is likely to buy in the next 7 days: product types (each with popular products of that
    /// type) and 12 products. mode=baseline (default) ranks by popularity in the last 7 days; mode=personalized uses
    /// the models and falls back to the baseline when they have no result.
    /// </summary>
    [HttpGet("recommendations/{customerId}")]
    [ProducesResponseType<RecommendationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetRecommendations(
        string customerId,
        [FromQuery] int limit = RecommendationService.DefaultLimit,
        [FromQuery] string mode = RecommendationService.BaselineMode,
        [FromQuery] bool requirePrediction = false,
        CancellationToken cancellationToken = default)
    {
        var result = await service.GetRecommendationsAsync(customerId, limit, mode, requirePrediction, cancellationToken);

        return result.Status switch
        {
            RecommendationStatus.Success => Ok(result.Response),
            RecommendationStatus.InvalidCustomerId => Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid customer ID",
                detail: "The customer ID must be a 64-character hexadecimal hash."),
            RecommendationStatus.InvalidLimit => Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid limit",
                detail: $"The limit must be between 1 and {RecommendationService.MaxLimit}."),
            RecommendationStatus.InvalidMode => Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid mode",
                detail: $"The mode must be '{RecommendationService.BaselineMode}' or '{RecommendationService.PersonalizedMode}'."),
            RecommendationStatus.CustomerNotFound => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Customer not found",
                detail: "No customer with this ID exists in the dataset."),
            RecommendationStatus.PredictionUnavailable => Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Prediction unavailable",
                detail: "This customer has no complete personal ranking. Choose another customer."),
            _ => throw new InvalidOperationException($"Unhandled recommendation status {result.Status}."),
        };
    }

    /// <summary>Example customers with personalized predictions for both product types and products.</summary>
    [HttpGet("example-customers")]
    [ProducesResponseType<IReadOnlyList<ExampleCustomer>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetExampleCustomers(CancellationToken cancellationToken = default)
        => Ok(await service.GetExampleCustomersAsync(cancellationToken));

    /// <summary>How the model and the baseline scored on the validation and test periods.</summary>
    [HttpGet("model-evaluation")]
    [ProducesResponseType<IReadOnlyList<ModelEvaluation>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetModelEvaluation(CancellationToken cancellationToken = default)
        => Ok(await service.GetModelEvaluationAsync(cancellationToken));
}
