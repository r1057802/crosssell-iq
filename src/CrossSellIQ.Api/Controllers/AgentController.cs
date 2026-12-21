using CrossSellIQ.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CrossSellIQ.Api.Controllers;

public sealed record AgentRequest(string? Message, string? CustomerId);

[ApiController]
[Route("api/agent")]
[Produces("application/json")]
public sealed class AgentController(AgentService agent, ILogger<AgentController> logger) : ControllerBase
{
    public const string RateLimitPolicy = "agent";

    /// <summary>Ask the AI agent a question about a customer's recommendations, for example "only accessories".</summary>
    [HttpPost]
    [RequestSizeLimit(16384)]
    [EnableRateLimiting(RateLimitPolicy)]
    [ProducesResponseType<AgentReply>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Ask([FromBody] AgentRequest request, CancellationToken cancellationToken)
    {
        if (!agent.IsConfigured)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Agent not available",
                detail: "The AI agent is not configured on this server.");
        }

        var message = request.Message?.Trim();
        if (string.IsNullOrEmpty(message) || message.Length > AgentService.MaxMessageLength)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Invalid message",
                detail: $"The message must contain between 1 and {AgentService.MaxMessageLength} characters.");
        }

        string? customerId = null;
        if (!string.IsNullOrWhiteSpace(request.CustomerId))
        {
            customerId = RecommendationService.NormalizeCustomerId(request.CustomerId);
            if (customerId is null)
            {
                return Problem(
                    statusCode: StatusCodes.Status400BadRequest,
                    title: "Invalid customer ID",
                    detail: "The customer ID must be a 64-character hexadecimal hash.");
            }
        }

        try
        {
            return Ok(await agent.AskAsync(message, customerId, cancellationToken));
        }
        catch (AgentRateLimitedException)
        {
            return Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Agent busy",
                detail: "The AI service has reached its free usage limit for now. Try again in a minute.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Details stay in the server log; the client gets a generic message.
            logger.LogError("Agent request failed ({ErrorType}, HTTP {Status}).",
                exception.GetType().Name, (exception as HttpRequestException)?.StatusCode);
            return Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "Agent unavailable",
                detail: "The AI service could not answer. Try again later.");
        }
    }
}
