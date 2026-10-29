using System.Diagnostics;
using System.Security.Claims;

namespace ShopEase.Middleware;

public sealed class RequestLoggingMiddleware(
    RequestDelegate next,
    ILogger<RequestLoggingMiddleware> logger)
{
    private readonly RequestDelegate _next = next;
    private readonly ILogger<RequestLoggingMiddleware> _logger = logger;

    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = Stopwatch.StartNew();
        using (_logger.BeginScope(new Dictionary<string, object?>
        {
            ["RequestId"] = context.TraceIdentifier
        }))
        {
            try
            {
                await _next(context);

                stopwatch.Stop();
                var userId = context.User
                    .FindFirstValue(ClaimTypes.NameIdentifier);
                _logger.LogInformation(
                    "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMilliseconds} ms for user {UserId}.",
                    context.Request.Method,
                    context.Request.Path,
                    context.Response.StatusCode,
                    stopwatch.ElapsedMilliseconds,
                    userId);
            }
            catch
            {
                stopwatch.Stop();
                var userId = context.User
                    .FindFirstValue(ClaimTypes.NameIdentifier);
                _logger.LogWarning(
                    "HTTP {Method} {Path} failed after {ElapsedMilliseconds} ms for user {UserId}. RequestId: {RequestId}",
                    context.Request.Method,
                    context.Request.Path,
                    stopwatch.ElapsedMilliseconds,
                    userId,
                    context.TraceIdentifier);

                throw;
            }
        }
    }
}
