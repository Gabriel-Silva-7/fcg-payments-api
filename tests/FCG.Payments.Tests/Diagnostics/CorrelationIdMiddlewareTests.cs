using System.Diagnostics;
using FCG.Payments.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FCG.Payments.Tests.Diagnostics;

public sealed class CorrelationIdMiddlewareTests
{
    [Fact]
    public void Resolve_keeps_a_valid_incoming_id()
    {
        Assert.Equal("abc-123_x.y", CorrelationIdMiddleware.Resolve("abc-123_x.y"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tem espaço")]
    [InlineData("linha\r\nnova")]
    public void Resolve_replaces_missing_or_invalid_ids(string? incoming)
    {
        var resolved = CorrelationIdMiddleware.Resolve(incoming);
        Assert.NotEqual(incoming, resolved);
        Assert.Equal(32, resolved.Length);
    }

    [Fact]
    public void Resolve_replaces_ids_longer_than_64_chars()
    {
        var tooLong = new string('a', 65);
        Assert.NotEqual(tooLong, CorrelationIdMiddleware.Resolve(tooLong));
    }

    [Fact]
    public async Task Invoke_sets_response_header_item_and_log_scope_with_traceparent()
    {
        using var activity = new Activity("teste").SetIdFormat(ActivityIdFormat.W3C).Start();
        var logger = new ScopeCapturingLogger();
        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.HeaderName] = "corr-1";
        IReadOnlyDictionary<string, object?>? seen = null;
        var middleware = new CorrelationIdMiddleware(_ => { seen = logger.Current; return Task.CompletedTask; }, logger);

        await middleware.InvokeAsync(context);

        Assert.Equal("corr-1", context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString());
        Assert.Equal("corr-1", context.Items[CorrelationIdMiddleware.HeaderName]);
        Assert.NotNull(seen);
        Assert.Equal("corr-1", seen["CorrelationId"]);
        Assert.Equal(activity.TraceId.ToString(), seen["TraceId"]);
        Assert.Equal(activity.SpanId.ToString(), seen["SpanId"]);
        Assert.Equal(activity.Id, seen["Traceparent"]);
        Assert.StartsWith("00-" + activity.TraceId, activity.Id);
        Assert.Null(logger.Current);
    }

    [Fact]
    public async Task Invoke_generates_an_id_when_header_is_absent()
    {
        var context = new DefaultHttpContext();
        var middleware = new CorrelationIdMiddleware(_ => Task.CompletedTask, new ScopeCapturingLogger());

        await middleware.InvokeAsync(context);

        Assert.Equal(32, context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString().Length);
    }

    private sealed class ScopeCapturingLogger : ILogger<CorrelationIdMiddleware>
    {
        public IReadOnlyDictionary<string, object?>? Current { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            Current = state as IReadOnlyDictionary<string, object?>;
            return new Release(this);
        }

        public bool IsEnabled(LogLevel logLevel) => false;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
        }

        private sealed class Release(ScopeCapturingLogger owner) : IDisposable
        {
            public void Dispose() => owner.Current = null;
        }
    }
}
