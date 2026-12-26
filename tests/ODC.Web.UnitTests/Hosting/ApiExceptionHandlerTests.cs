using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.SharedKernel.Domain;
using ODC.Web.Hosting;
using StackExchange.Redis;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// How exceptions of the API become problem details (RFC 9457), with a code for the client and nothing internal.
/// </summary>
public sealed class ApiExceptionHandlerTests
{
    [Theory]
    [InlineData("domain", 400, "validation")]
    [InlineData("bad-request", 413, "bad_request")]
    [InlineData("forbidden", 403, "forbidden")]
    [InlineData("sign-in-ended", 401, "unauthenticated")]
    [InlineData("concurrency", 409, "concurrency")]
    [InlineData("duplicate", 409, "duplicate")]
    [InlineData("command-timeout", 503, "database_busy")]
    [InlineData("statement-timeout", 503, "database_busy")]
    [InlineData("deadlock", 503, "database_busy")]
    [InlineData("syntax", 500, "internal_error")]
    [InlineData("cancelled", 500, "internal_error")]
    [InlineData("other", 500, "internal_error")]
    [InlineData("sign-in-unavailable", 503, "sign_in_unavailable")]
    public async Task Exceptions_of_the_api_become_problem_details_without_internals(string kind, int status, string code)
    {
        Exception exception = kind switch
        {
            "domain" => new DomainException("Назва обов'язкова."),
            "bad-request" => new BadHttpRequestException("too large", StatusCodes.Status413PayloadTooLarge),
            "forbidden" => new UnauthorizedAccessException("needs roles.manage"),
            "sign-in-ended" => new SignInEndedException("secret account"),
            "sign-in-unavailable" => new SignInUnavailableException("secret token"),
            "concurrency" => new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException("row secret changed"),
            "duplicate" => new Microsoft.EntityFrameworkCore.DbUpdateException("save failed", new Npgsql.PostgresException("duplicate key secret", "ERROR", "ERROR", Npgsql.PostgresErrorCodes.UniqueViolation)),
            "command-timeout" => new Npgsql.NpgsqlException("reading from secret", new TimeoutException()),
            "statement-timeout" => Refused(Npgsql.PostgresErrorCodes.QueryCanceled),
            "deadlock" => new Microsoft.EntityFrameworkCore.Storage.RetryLimitExceededException("secret", new Microsoft.EntityFrameworkCore.DbUpdateException("save failed", Refused(Npgsql.PostgresErrorCodes.DeadlockDetected))),
            "syntax" => Refused(Npgsql.PostgresErrorCodes.SyntaxError),
            "cancelled" => new OperationCanceledException("secret", Refused(Npgsql.PostgresErrorCodes.QueryCanceled)),
            _ => new InvalidOperationException("Connection string password=secret"),
        };
        var context = Request("/api/v1/roles");

        var handled = await new ApiExceptionHandler(context.RequestServices.GetRequiredService<IProblemDetailsService>(), new LogThrottle(new FakeTimeProvider()), NullLogger<ApiExceptionHandler>.Instance)
            .TryHandleAsync(context, exception, TestContext.Current.CancellationToken);

        Assert.True(handled);
        Assert.Equal(status, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        var body = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("secret", body, StringComparison.Ordinal);
        Assert.DoesNotContain("roles.manage", body, StringComparison.Ordinal);
        Assert.Equal(code, JsonElement.Parse(body).GetProperty("code").GetString());
        if (kind == "domain")
        {
            Assert.Contains("Назва обов'язкова.", JsonElement.Parse(body).GetProperty("detail").GetString(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("/api/v1/live", true, 503, "realtime_unavailable", 1)]
    [InlineData("/api/v1/live/negotiate", false, 503, "realtime_unavailable", 1)]
    [InlineData("/api/v1/documents", true, 500, "internal_error", 2)]
    public async Task A_backplane_that_does_not_answer_refuses_the_live_connection_alone(string path, bool timeout, int status, string code, int lines)
    {
        Exception redis = timeout
            ? new RedisTimeoutException("secret", CommandStatus.Unknown)
            : new RedisConnectionException(ConnectionFailureType.UnableToConnect, "secret");
        var logger = new RecordingLogger<ApiExceptionHandler>();
        var throttle = new LogThrottle(new FakeTimeProvider());
        for (var i = 0; i < 2; i++)
        {
            var context = Request(path);
            Assert.True(await new ApiExceptionHandler(context.RequestServices.GetRequiredService<IProblemDetailsService>(), throttle, logger)
                .TryHandleAsync(context, new InvalidOperationException("the hub", redis), TestContext.Current.CancellationToken));

            Assert.Equal(status, context.Response.StatusCode);
            context.Response.Body.Position = 0;
            using var body = await JsonDocument.ParseAsync(context.Response.Body, default, TestContext.Current.CancellationToken);
            Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        }

        // One warning a minute for the live connections, an error for every other failure.
        Assert.Equal(lines, logger.Messages.Count);
    }

    [Fact]
    public async Task Exceptions_outside_the_api_are_left_to_the_page_handler()
    {
        var context = Request("/documents");

        var handled = await new ApiExceptionHandler(context.RequestServices.GetRequiredService<IProblemDetailsService>(), new LogThrottle(new FakeTimeProvider()), NullLogger<ApiExceptionHandler>.Instance)
            .TryHandleAsync(context, new InvalidOperationException(), TestContext.Current.CancellationToken);

        Assert.False(handled);
    }

    [Fact]
    public async Task A_request_outside_the_api_that_cannot_be_read_is_answered_and_logged_once_a_minute()
    {
        // Review PIPE-02: anybody can send one, and each was an error of the log with its stack.
        var logger = new RecordingLogger<ApiExceptionHandler>();
        var throttle = new LogThrottle(new FakeTimeProvider());
        for (var i = 0; i < 3; i++)
        {
            var context = Request("/csp-reports");

            var handled = await new ApiExceptionHandler(context.RequestServices.GetRequiredService<IProblemDetailsService>(), throttle, logger)
                .TryHandleAsync(context, new BadHttpRequestException("too large", StatusCodes.Status413PayloadTooLarge), TestContext.Current.CancellationToken);

            Assert.True(handled);
            Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
        }

        Assert.Single(logger.Messages);
    }

    /// <summary>
    /// A refusal of PostgreSQL.
    /// </summary>
    /// <param name="state">The SQLSTATE.</param>
    /// <returns>The exception.</returns>
    private static Npgsql.PostgresException Refused(string state) => new("refused secret", "ERROR", "ERROR", state);

    /// <summary>
    /// Builds a request whose services write problem details.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <returns>The context with a readable body.</returns>
    private static DefaultHttpContext Request(string path)
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider() };
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        return context;
    }
}
