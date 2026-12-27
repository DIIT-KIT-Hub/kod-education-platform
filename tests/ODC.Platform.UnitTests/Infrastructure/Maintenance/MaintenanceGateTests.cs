using System.Diagnostics.Metrics;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.SharedKernel.Access;

namespace ODC.Platform.UnitTests.Infrastructure.Maintenance;

/// <summary>
/// The gate of a maintenance (ADR 0011): what passes in every phase, by the method, the mark of the address and the bypass,
/// and the refusal: 503 with its code, the state of the maintenance and when to ask again.
/// </summary>
public sealed class MaintenanceGateTests : IDisposable
{
    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 20, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _time = new(Now);

    /// <summary>
    /// The services of the requests.
    /// </summary>
    private readonly ServiceProvider _services = new ServiceCollection()
        .AddLogging()
        .AddMetrics()
        .AddProblemDetails()
        .ConfigureHttpJsonOptions(static options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()))
        .BuildServiceProvider();

    /// <summary>
    /// The maintenance as the process knows it.
    /// </summary>
    private readonly MaintenanceState _state;

    /// <summary>
    /// The bypass.
    /// </summary>
    private readonly MaintenanceBypass _bypass = new(new EphemeralDataProtectionProvider());

    /// <summary>
    /// The metrics.
    /// </summary>
    private readonly OdcMetrics _metrics;

    /// <summary>
    /// What the gate logged.
    /// </summary>
    private readonly RecordingLogger<MaintenanceMiddleware> _logger = new();

    /// <summary>
    /// The gate.
    /// </summary>
    private readonly MaintenanceMiddleware _gate;

    /// <summary>
    /// Whether the last request passed.
    /// </summary>
    private bool _passed;

    /// <summary>
    /// Initializes a new instance of the <see cref="MaintenanceGateTests"/> class.
    /// </summary>
    public MaintenanceGateTests()
    {
        // The state is set by the tests: no database is read.
        _state = new MaintenanceState(_services.GetRequiredService<IServiceScopeFactory>(), _time, NullLogger<MaintenanceState>.Instance);
        _metrics = new OdcMetrics(_services.GetRequiredService<IMeterFactory>());
        _gate = new MaintenanceMiddleware(
            _ =>
            {
                _passed = true;
                return Task.CompletedTask;
            },
            _state,
            _bypass,
            _time,
            _metrics,
            new LogThrottle(_time),
            _logger);
    }

    /// <summary>
    /// Every phase with a safe and a changing method, every mark and the bypass.
    /// </summary>
    /// <returns>The phase, the method, the mark, the bypass and whether the request passes.</returns>
    public static TheoryData<MaintenancePhase, string, MaintenanceReach?, bool, bool> Rule()
    {
        var data = new TheoryData<MaintenancePhase, string, MaintenanceReach?, bool, bool>();
        foreach (var phase in Enum.GetValues<MaintenancePhase>())
        {
            foreach (var method in (string[])["GET", "HEAD", "OPTIONS", "POST", "PUT", "PATCH", "DELETE"])
            {
                var safe = method is "GET" or "HEAD" or "OPTIONS";
                foreach (var mark in (MaintenanceReach?[])[null, MaintenanceReach.ReadOnly, MaintenanceReach.Always])
                {
                    var passes = phase switch
                    {
                        MaintenancePhase.ReadOnly => safe || mark is not null,
                        MaintenancePhase.Full => mark == MaintenanceReach.Always,
                        _ => true,
                    };
                    data.Add(phase, method, mark, false, passes);
                    data.Add(phase, method, mark, true, true);
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Rule))]
    public async Task The_phase_the_method_the_mark_and_the_bypass_decide(MaintenancePhase phase, string method, MaintenanceReach? mark, bool bypass, bool passes)
    {
        Show(phase);
        var context = Request(method, mark is { } reach ? [new DuringMaintenanceAttribute(reach, "test")] : []);
        if (bypass)
        {
            TurnBypassOn(context);
        }

        await _gate.InvokeAsync(context);

        Assert.Equal(passes, _passed);
        Assert.Equal(passes ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);

        // The request's line in the log goes by this mark: a refusal is no failure of the server.
        Assert.Equal(!passes, MaintenanceMiddleware.Refused(context));
    }

    [Theory]
    [InlineData(MaintenancePhase.ReadOnly, "GET", true)]
    [InlineData(MaintenancePhase.ReadOnly, "POST", false)]
    [InlineData(MaintenancePhase.Full, "GET", false)]
    public async Task An_address_nothing_is_mapped_at_has_no_mark(MaintenancePhase phase, string method, bool passes)
    {
        Show(phase);
        var context = Request(method);
        context.SetEndpoint(null);

        await _gate.InvokeAsync(context);

        Assert.Equal(passes, _passed);
    }

    [Fact]
    public async Task A_mark_of_the_address_goes_before_that_of_its_group()
    {
        Show(MaintenancePhase.Full);

        await _gate.InvokeAsync(Request("GET", [new DuringMaintenanceAttribute(MaintenanceReach.Always, "group"), new DuringMaintenanceAttribute(MaintenanceReach.ReadOnly, "address")]));

        Assert.False(_passed);
    }

    [Theory]
    [InlineData(MaintenancePhase.ReadOnly, "maintenance_read_only", "ReadOnly")]
    [InlineData(MaintenancePhase.Full, "maintenance", "Full")]
    public async Task The_refusal_names_its_code_and_carries_the_state(MaintenancePhase phase, string code, string name)
    {
        Show(phase);
        var context = Request("POST");
        context.Request.Headers.Cookie = "__Host-Http-odc.at=kept";

        await _gate.InvokeAsync(context);

        Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
        Assert.StartsWith("application/problem+json", context.Response.ContentType, StringComparison.Ordinal);
        Assert.Equal(0, context.Response.Headers.SetCookie.Count);
        Assert.False(context.Response.Headers.ContainsKey("Clear-Site-Data"));
        using var body = await ReadAsync(context);
        var problem = body.RootElement;
        Assert.Equal(503, problem.GetProperty("status").GetInt32());
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.StartsWith("Триває обслуговування", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("traceId").GetString()));
        var notice = problem.GetProperty("maintenance");
        Assert.Equal(name, notice.GetProperty("phase").GetString());
        Assert.Equal(Now, notice.GetProperty("now").GetDateTimeOffset());
        var window = notice.GetProperty("window");
        Assert.Equal(_state.Snapshot.WindowId, window.GetProperty("id").GetGuid());
        Assert.False(window.GetProperty("overrun").GetBoolean());
        Assert.Equal("Оновлюємо сервер", window.GetProperty("message").GetString());
    }

    [Fact]
    public async Task The_refusal_speaks_the_language_of_the_request()
    {
        Show(MaintenancePhase.Full);
        var context = Request("GET");
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-GB");
            await _gate.InvokeAsync(context);
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }

        using var body = await ReadAsync(context);
        Assert.Equal("The cabinet is under maintenance. Try again later.", body.RootElement.GetProperty("detail").GetString());
        Assert.Equal("We are updating the server", body.RootElement.GetProperty("maintenance").GetProperty("window").GetProperty("message").GetString());
    }

    [Theory]
    [InlineData(1, 30, 60)]
    [InlineData(300, 300, 330)]
    [InlineData(3600, 900, 930)]
    [InlineData(0, 60, 120)]
    [InlineData(-3600, 60, 120)]
    public async Task The_client_is_told_when_to_ask_again(int secondsLeft, int least, int most)
    {
        Show(MaintenancePhase.Full);
        _time.SetUtcNow(_state.Snapshot.EndsAt.AddSeconds(-secondsLeft));

        for (var i = 0; i < 50; i++)
        {
            var context = Request("GET");
            await _gate.InvokeAsync(context);

            Assert.InRange(int.Parse(context.Response.Headers.RetryAfter.ToString(), NumberStyles.None, CultureInfo.InvariantCulture), least, most);
        }
    }

    [Fact]
    public async Task An_overrun_window_goes_on_and_says_so()
    {
        Show(MaintenancePhase.Full);
        _time.SetUtcNow(_state.Snapshot.EndsAt.AddMinutes(5));
        var context = Request("GET");

        await _gate.InvokeAsync(context);

        using var body = await ReadAsync(context);
        Assert.True(body.RootElement.GetProperty("maintenance").GetProperty("window").GetProperty("overrun").GetBoolean());
    }

    [Fact]
    public async Task SCIM_is_refused_in_its_own_form()
    {
        Show(MaintenancePhase.ReadOnly);
        var context = Request("POST", [new ScimAttribute()]);

        await _gate.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.StartsWith("application/scim+json", context.Response.ContentType, StringComparison.Ordinal);
        Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
        Assert.False(string.IsNullOrEmpty(context.Response.Headers.RetryAfter.ToString()));
        using var body = await ReadAsync(context);
        Assert.Equal("urn:ietf:params:scim:api:messages:2.0:Error", Assert.Single(body.RootElement.GetProperty("schemas").EnumerateArray()).GetString());
        Assert.Equal("503", body.RootElement.GetProperty("status").GetString());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("detail").GetString()));
    }

    [Theory]
    [InlineData("HTTP/1.1", 1024L, "close")]
    [InlineData("HTTP/1.1", null, "")]
    [InlineData("HTTP/2", 1024L, "")]
    public async Task An_unread_body_ends_the_connection_of_HTTP_1(string protocol, long? length, string expected)
    {
        Show(MaintenancePhase.Full);
        var context = Request("POST");
        context.Request.Protocol = protocol;
        context.Request.ContentLength = length;

        await _gate.InvokeAsync(context);

        Assert.Equal(expected, context.Response.Headers.Connection.ToString());
    }

    [Fact]
    public async Task Refusals_are_counted_each_and_logged_once_a_minute()
    {
        Show(MaintenancePhase.Full);
        var modes = new List<string?>();
        using var listener = Listen("odc.maintenance.refusals");
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) => modes.Add(tags[0].Value as string));
        listener.Start();

        await _gate.InvokeAsync(Request("GET"));
        await _gate.InvokeAsync(Request("POST"));
        Show(MaintenancePhase.ReadOnly);
        await _gate.InvokeAsync(Request("POST"));

        Assert.Equal(["full", "full", "read_only"], modes);
        Assert.Equal(2, _logger.Messages.Count);
    }

    [Fact]
    public async Task The_request_line_of_the_log_learns_the_code()
    {
        Show(MaintenancePhase.Full);
        var statistics = RequestStatistics.Begin();

        await _gate.InvokeAsync(Request("GET"));

        Assert.Equal("maintenance", statistics.ErrorCode);
    }

    [Fact]
    public void The_phase_is_one_gauge_whoever_asks_for_it()
    {
        var values = new List<int>();
        using var listener = Listen("odc.maintenance.phase");
        listener.SetMeasurementEventCallback<int>((_, value, _, _) => values.Add(value));
        listener.Start();

        _metrics.ObserveMaintenancePhase(() => (int)_state.Phase);
        _metrics.ObserveMaintenancePhase(static () => -1);
        listener.RecordObservableInstruments();
        Show(MaintenancePhase.Full);
        listener.RecordObservableInstruments();

        Assert.Equal([0, 3], values);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _state.Dispose();
        _services.Dispose();
    }

    /// <summary>
    /// Reads the answer.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>Its JSON.</returns>
    private static async Task<JsonDocument> ReadAsync(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return await JsonDocument.ParseAsync(context.Response.Body, default, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Brings the cabinet into a phase, with an hour until the planned end of a maintenance that has begun.
    /// </summary>
    /// <param name="phase">The phase.</param>
    private void Show(MaintenancePhase phase)
    {
        if (phase == MaintenancePhase.None)
        {
            _state.Show(MaintenanceSnapshot.None);
            return;
        }

        var starts = phase == MaintenancePhase.Announced ? Now.AddHours(1) : Now;
        var mode = phase == MaintenancePhase.Full ? MaintenanceMode.Full : MaintenanceMode.ReadOnly;
        _state.Show(new MaintenanceSnapshot(new MaintenanceWindow(mode, starts, starts.AddHours(1), Now, false, "Оновлюємо сервер", "We are updating the server", null, Now, TimeSpan.FromHours(72))));
        Assert.Equal(phase, _state.Phase);
    }

    /// <summary>
    /// A request to an address with the given metadata.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="metadata">What the address is marked with.</param>
    /// <returns>The request.</returns>
    private DefaultHttpContext Request(string method, params object[] metadata)
    {
        var context = new DefaultHttpContext { RequestServices = _services };
        context.Request.Method = method;
        context.Request.Path = "/api/v1/documents";
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(static _ => Task.CompletedTask, new EndpointMetadataCollection(metadata), "test"));
        return context;
    }

    /// <summary>
    /// Signs a platform administrator in and gives the request the cookie of their bypass. Without a begun window there is
    /// nothing to bypass.
    /// </summary>
    /// <param name="context">The request.</param>
    private void TurnBypassOn(HttpContext context)
    {
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(AppClaimTypes.Subject, Guid.NewGuid().ToString()),
                new Claim(AppClaimTypes.SessionId, Guid.NewGuid().ToString()),
                new Claim(AppClaimTypes.Permission, Permissions.Administration.AllOrganizations),
            ],
            "Jwt"));
        if (_state.Snapshot.WindowId is { } window)
        {
            var given = new DefaultHttpContext { User = context.User };
            _bypass.Begin(given, window);
            context.Request.Headers.Cookie = given.Response.Headers.SetCookie[0]!.Split(';')[0];
        }
    }

    /// <summary>
    /// Listens to one instrument of this test's container.
    /// </summary>
    /// <param name="name">The instrument.</param>
    /// <returns>The listener, not started.</returns>
    private MeterListener Listen(string name)
    {
        var factory = _services.GetRequiredService<IMeterFactory>();
        return new MeterListener
        {
            InstrumentPublished = (instrument, listener) =>
            {
                if (ReferenceEquals(instrument.Meter.Scope, factory) && instrument.Name == name)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
    }
}
