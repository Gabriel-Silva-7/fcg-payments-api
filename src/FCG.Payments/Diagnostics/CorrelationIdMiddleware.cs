using System.Diagnostics;

namespace FCG.Payments.Diagnostics;

/// <summary>
/// Garante um correlation id por requisição (aceita o enviado pelo chamador, se válido) e o expõe
/// na resposta e nos logs junto com os campos W3C do Activity corrente (traceparent, trace id, span id).
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";
    private const int MaxLength = 64;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = Resolve(context.Request.Headers[HeaderName].ToString());
        context.Items[HeaderName] = correlationId;
        context.Response.Headers[HeaderName] = correlationId;

        var activity = Activity.Current;
        activity?.SetTag("correlation.id", correlationId);

        var scope = new Dictionary<string, object?>
        {
            ["CorrelationId"] = correlationId,
            ["TraceId"] = activity?.TraceId.ToString(),
            ["SpanId"] = activity?.SpanId.ToString(),
            ["Traceparent"] = activity?.Id
        };
        using (logger.BeginScope(scope))
            await next(context);
    }

    /// <summary>Aceita só valores curtos e sem caracteres de controle/espaço; caso contrário gera um novo.</summary>
    public static string Resolve(string? incoming) =>
        IsValid(incoming) ? incoming! : Guid.NewGuid().ToString("N");

    private static bool IsValid(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxLength) return false;
        foreach (var c in value)
            if (!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) return false;
        return true;
    }
}

public static class StructuredLoggingExtensions
{
    /// <summary>Logs em JSON de uma linha com escopos (CorrelationId, TraceId, SpanId, Traceparent).</summary>
    public static ILoggingBuilder AddStructuredLogging(this ILoggingBuilder logging) =>
        logging.AddJsonConsole(options =>
        {
            options.IncludeScopes = true;
            options.UseUtcTimestamp = true;
            options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        });

    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) =>
        app.UseMiddleware<CorrelationIdMiddleware>();
}
