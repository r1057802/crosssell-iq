using System.Threading.RateLimiting;
using CrossSellIQ.Api.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using CrossSellIQ.Api.Data;
using CrossSellIQ.Api.Repositories;
using CrossSellIQ.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Stop at startup with a clear error when the database path is missing from the configuration.
builder.Services.AddOptions<DuckDbOptions>()
    .Bind(builder.Configuration.GetSection(DuckDbOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
builder.Services.AddSingleton<DuckDbConnectionFactory>();
builder.Services.AddScoped<IRecommendationRepository, DuckDbRecommendationRepository>();
builder.Services.AddScoped<RecommendationService>();

// The AI agent, backed by the Gemini API. Without GEMINI_API_KEY the agent endpoint answers 503 and the rest of
// the app works as before.
builder.Services.Configure<AgentOptions>(builder.Configuration.GetSection(AgentOptions.SectionName));
builder.Services.AddScoped<AgentTools>();
builder.Services.AddHttpClient<AgentService>(client =>
{
    client.BaseAddress = AgentService.GeminiBaseAddress;
    client.Timeout = TimeSpan.FromSeconds(60);
});

// Limit each direct peer before consuming the shared Gemini quota. Never trust raw forwarding headers.
builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    var quota = builder.Configuration.GetValue("Agent:RequestsPerMinute", 4);
    var perPeer = builder.Configuration.GetValue("Agent:PeerRequestsPerMinute", 3);
    static FixedWindowRateLimiterOptions Window(int limit) => new()
    {
        PermitLimit = limit,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0
    };
    limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName == AgentController.RateLimitPolicy
            ? RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => Window(perPeer))
            : RateLimitPartition.GetNoLimiter("public"));
    limiter.AddPolicy(AgentController.RateLimitPolicy, _ =>
        RateLimitPartition.GetFixedWindowLimiter("gemini", _ => Window(quota)));
});

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DatabaseUnavailableExceptionHandler>();

builder.Services.AddHealthChecks()
    .AddCheck<DuckDbHealthCheck>("database");

var app = builder.Build();

// Unexpected errors return a generic problem response without stack traces, also in Development.
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // Kestrel rejects oversized bodies while reading JSON, before the controller runs.
    StatusCodeSelector = error => error is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge }
        ? StatusCodes.Status413PayloadTooLarge
        : StatusCodes.Status500InternalServerError
});
app.UseStatusCodePages();

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Content-Security-Policy"] =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self'; connect-src 'self'; " +
        "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
    // Tells browsers to use HTTPS only. Azure terminates TLS before the request reaches the app, so the
    // header is set directly instead of with UseHsts(), which only adds it to requests the app sees as HTTPS.
    // Browsers ignore it over plain HTTP, so local Docker runs are not affected.
    if (!app.Environment.IsDevelopment())
    {
        headers["Strict-Transport-Security"] = "max-age=31536000";
    }
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRateLimiter();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

// Makes Program visible to the integration tests (WebApplicationFactory).
public partial class Program;
