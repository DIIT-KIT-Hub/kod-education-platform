using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Web.Logging;
using ODC.Web.Realtime;
using Serilog.Events;

namespace ODC.Web.UnitTests.Logging;

/// <summary>
/// The level of a request's line when the server answered 503 (review R4-C06): a refusal the server chose — a lane
/// without a free turn, a service that is away — is one warning a minute for each code of the answer, with the number of
/// the answers it stands for, and never an error; an exception and every other failure stay errors.
/// </summary>
public sealed class RequestLineLevelTests
{
    /// <summary>
    /// The clock of the throttle.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData("server_busy")]
    [InlineData("image_busy")]
    [InlineData("session_renewal_skipped")]
    [InlineData("signing_unavailable")]
    public void A_refusal_with_503_is_a_warning_once_a_minute_and_never_an_error(string code)
    {
        using var services = Services();

        var first = Answered(services, StatusCodes.Status503ServiceUnavailable, code);
        Assert.Equal(LogEventLevel.Warning, LoggingExtensions.LevelOf(first, 12, null));
        Assert.Equal(1, LoggingExtensions.RefusalsOf(first));

        for (var i = 0; i < 20; i++)
        {
            var folded = Answered(services, StatusCodes.Status503ServiceUnavailable, code);
            Assert.Equal(LogEventLevel.Information, LoggingExtensions.LevelOf(folded, 12, null));
            Assert.Null(LoggingExtensions.RefusalsOf(folded));
        }

        _time.Advance(TimeSpan.FromMinutes(1));
        var next = Answered(services, StatusCodes.Status503ServiceUnavailable, code);
        Assert.Equal(LogEventLevel.Warning, LoggingExtensions.LevelOf(next, 12, null));
        Assert.Equal(21, LoggingExtensions.RefusalsOf(next));
    }

    [Fact]
    public void Each_code_has_a_warning_of_its_own_and_an_answer_without_one_counts_with_the_others_like_it()
    {
        using var services = Services();

        Assert.Equal(LogEventLevel.Warning, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, "server_busy"), 12, null));
        Assert.Equal(LogEventLevel.Warning, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, "image_busy"), 12, null));
        Assert.Equal(LogEventLevel.Information, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, "server_busy"), 12, null));

        Assert.Equal(LogEventLevel.Warning, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, null), 12, null));
        Assert.Equal(LogEventLevel.Information, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, null), 12, null));

        // A code is a constant of the server; one that is not short is not kept as a kind of its own.
        Assert.Equal(LogEventLevel.Information, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, new string('x', 200)), 12, null));
    }

    [Fact]
    public void A_folded_refusal_is_an_ordinary_line_however_long_it_waited_for_its_turn()
    {
        using var services = Services();
        Assert.Equal(LogEventLevel.Warning, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, "signature_busy"), 10_000, null));

        Assert.Equal(LogEventLevel.Information, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, "signature_busy"), 10_000, null));
        Assert.Equal(LogEventLevel.Debug, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, "signature_busy", "/health/ready"), 12, null));
        Assert.Equal(LogEventLevel.Debug, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, "signature_busy", LiveHub.Route + "/negotiate"), 12, null));
    }

    [Fact]
    public void An_exception_and_every_other_failure_of_the_server_stay_errors()
    {
        using var services = Services();

        // An exception nothing handled, whatever status the answer has by then.
        var failed = Answered(services, StatusCodes.Status503ServiceUnavailable, "server_busy");
        Assert.Equal(LogEventLevel.Error, LoggingExtensions.LevelOf(failed, 12, new InvalidOperationException("It failed.")));
        Assert.Null(LoggingExtensions.RefusalsOf(failed));

        Assert.Equal(LogEventLevel.Error, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status500InternalServerError, "internal_error"), 12, null));
        Assert.Equal(LogEventLevel.Error, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status502BadGateway, null), 12, null));
        Assert.Equal(LogEventLevel.Error, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status504GatewayTimeout, null), 12, null));

        // The errors took nothing from the refusals' count: the first refusal is still the warning.
        Assert.Equal(LogEventLevel.Warning, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status503ServiceUnavailable, "server_busy"), 12, null));
    }

    [Fact]
    public void The_other_lines_keep_their_levels()
    {
        using var services = Services();

        Assert.Equal(LogEventLevel.Information, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status200OK, null), 12, null));
        Assert.Equal(LogEventLevel.Information, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status429TooManyRequests, "too_many_requests"), 12, null));
        Assert.Equal(LogEventLevel.Warning, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status200OK, null), 3_500, null));
        Assert.Equal(LogEventLevel.Debug, LoggingExtensions.LevelOf(Answered(services, StatusCodes.Status200OK, null, "/assets/index.js"), 12, null));
    }

    /// <summary>
    /// A request the server answered.
    /// </summary>
    /// <param name="services">The services of the host.</param>
    /// <param name="status">The status of the answer.</param>
    /// <param name="code">The code of the problem it answered, or <see langword="null"/> for an answer without one.</param>
    /// <param name="path">The path of the request.</param>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Answered(ServiceProvider services, int status, string? code, string path = "/api/v1/auth/login")
    {
        var statistics = RequestStatistics.Begin();
        if (code is not null)
        {
            statistics.Answered(code);
        }

        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Path = path;
        context.Response.StatusCode = status;
        return context;
    }

    /// <summary>
    /// The services a request's line asks: the throttle on the clock of the test.
    /// </summary>
    /// <returns>The services.</returns>
    private ServiceProvider Services()
        => new ServiceCollection().AddSingleton<TimeProvider>(_time).AddSingleton<LogThrottle>().BuildServiceProvider();
}
