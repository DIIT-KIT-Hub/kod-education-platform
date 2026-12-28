using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Web.Telemetry;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using OpenTelemetry.Trace;

namespace ODC.Web.UnitTests.Telemetry;

/// <summary>
/// What <c>AddApplicationTelemetry</c> registers (review R4-D04): <see cref="SpanRedactionTests"/> hold what each redactor
/// takes out, and this a host whose tracer really has them, so a line lost from the registration fails a test instead of
/// sending secrets to the collector. A request over a real Kestrel, whose handler sends a statement and calls another
/// server, as the spans the processors of the tracer got.
/// </summary>
public sealed class TelemetryRegistrationTests : IAsyncLifetime
{
    /// <summary>
    /// A statement that carries a secret.
    /// </summary>
    private const string SecretStatement = "ALTER ROLE odc_app PASSWORD 'SCRAM-SHA-256$4096:x'";

    /// <summary>
    /// The trace a caller chose.
    /// </summary>
    private const string ChosenTrace = "0af7651916cd43dd8448eb211c80319c";

    /// <summary>
    /// The content root: empty, so no settings of the host are read.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The spans that were recorded.
    /// </summary>
    private readonly SpanLog _spans = new();

    /// <summary>
    /// The propagator of the process before the test: the registration sets one of its own for the whole process.
    /// </summary>
    private readonly DistributedContextPropagator _hostPropagator = DistributedContextPropagator.Current;

    /// <summary>
    /// The propagator of OpenTelemetry before the test.
    /// </summary>
    private readonly TextMapPropagator _sdkPropagator = Propagators.DefaultTextMapPropagator;

    /// <summary>
    /// The trace contexts the server called by the handler was given.
    /// </summary>
    private readonly ConcurrentQueue<string> _sent = new();

    /// <summary>
    /// The site.
    /// </summary>
    private WebApplication? _site;

    /// <summary>
    /// The client of the test and of the handler; made after the registration, whose propagator it takes.
    /// </summary>
    private HttpClient? _client;

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = _folder.Path });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.AddApplicationTelemetry();

        // After the cabinet's own processors: what is kept here is what an exporter would get.
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(_spans));
        var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        _client = client;

        _site = builder.Build();
        _site.MapGet("/api/v1/verification/{code}", async context =>
        {
            using (var statement = OdcTelemetry.Source.StartActivity("a statement of the test", ActivityKind.Client))
            {
                statement?.SetTag("db.query.text", SecretStatement);
            }

            using var answer = await client.GetAsync(new Uri($"http://{context.Request.Host}/range/21BD1"), context.RequestAborted);
            context.Response.StatusCode = (int)answer.StatusCode;
        });
        _site.MapGet("/range/{prefix}", context =>
        {
            _sent.Enqueue(context.Request.Headers.TraceParent.ToString());
            return Task.CompletedTask;
        });
        await _site.StartAsync(TestContext.Current.CancellationToken);
        client.BaseAddress = new Uri(_site.Urls.First());
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _client?.Dispose();
        if (_site is not null)
        {
            await _site.DisposeAsync();
        }

        DistributedContextPropagator.Current = _hostPropagator;
        Sdk.SetDefaultTextMapPropagator(_sdkPropagator);
        _spans.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task The_spans_of_a_request_reach_the_exporter_without_their_secrets()
    {
        var served = await ServedAsync();

        Assert.Equal("/api/v1/verification/***", served.GetTagItem("url.path"));

        var children = _spans.Ended.Where(s => s.TraceId == served.TraceId && s.Kind == ActivityKind.Client).ToList();
        var statement = Assert.Single(children, static s => s.Source.Name == OdcTelemetry.Name);
        Assert.Null(statement.GetTagItem("db.query.text"));
        Assert.True(statement.GetTagItem("odc.db.statement_redacted") is true);

        var call = Assert.Single(children, static s => s.Source.Name != OdcTelemetry.Name);
        Assert.Equal(_client!.BaseAddress!.AbsoluteUri, call.GetTagItem("url.full"));

        foreach (var secret in (string[])["0123-4567", "21BD1", "SCRAM"])
        {
            Assert.DoesNotContain(
                children.Append(served).SelectMany(static s => s.TagObjects),
                tag => tag.Value?.ToString()?.Contains(secret, StringComparison.Ordinal) == true);
        }
    }

    [Fact]
    public async Task No_trace_context_comes_in_from_a_caller_or_leaves_with_a_call()
    {
        var served = await ServedAsync();

        Assert.NotEqual(ChosenTrace, served.TraceId.ToHexString());
        Assert.Equal(string.Empty, Assert.Single(_sent));
        Assert.IsType<ClosedPropagator>(_site!.Services.GetRequiredService<DistributedContextPropagator>());
    }

    [Fact]
    public void A_query_the_background_repeats_outside_a_trace_is_not_recorded()
    {
        Activity.Current = null;
        using (var polled = OdcTelemetry.Source.StartActivity("a query of the background", ActivityKind.Client))
        {
            Assert.False(polled?.Recorded ?? false);
        }

        // While work that opened a span of its own is.
        using var work = OdcTelemetry.Source.StartActivity("work of the background", ActivityKind.Consumer);
        Assert.NotNull(work);
        Assert.True(work.Recorded);
        using var query = OdcTelemetry.Source.StartActivity("its query", ActivityKind.Client);
        Assert.NotNull(query);
        Assert.True(query.Recorded);
    }

    /// <summary>
    /// Asks for a printed copy by its code, with a trace context the caller chose, and waits for the request's span, which
    /// ends after the answer.
    /// </summary>
    /// <returns>The span of the request.</returns>
    private async Task<Activity> ServedAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/verification/ORG-0123-4567", UriKind.Relative));
        request.Headers.Add("traceparent", $"00-{ChosenTrace}-b7ad6b7169203331-01");
        using var response = await _client!.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode);

        // The tests of other classes serve requests at the same time, and the tracer listens to the whole process: only
        // this one asks for a printed copy.
        return await Eventually.GetAsync(
            () => Task.FromResult(_spans.Ended.FirstOrDefault(static s => s.Kind == ActivityKind.Server
                && s.GetTagItem("url.path") is string path
                && path.StartsWith("/api/v1/verification/", StringComparison.Ordinal))),
            TimeSpan.FromSeconds(15),
            "The span of the request ended");
    }

    /// <summary>
    /// The last processor of the tracer: keeps the spans an exporter would get.
    /// </summary>
    private sealed class SpanLog : BaseProcessor<Activity>
    {
        /// <summary>
        /// The spans that ended.
        /// </summary>
        private readonly ConcurrentQueue<Activity> _ended = new();

        /// <summary>
        /// Gets the spans that ended so far.
        /// </summary>
        public IReadOnlyCollection<Activity> Ended => _ended;

        /// <inheritdoc />
        public override void OnEnd(Activity data) => _ended.Enqueue(data);
    }
}
