using Microsoft.Extensions.Logging;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Platform.UnitTests.Messaging;

/// <summary>
/// The request log of the pipeline (<c>LoggingDecorator</c>): the scope of a request, the safe values it logs, the level
/// of each outcome.
/// </summary>
public sealed class RequestLoggingTests
{
    /// <summary>
    /// The signed-in user of the requests.
    /// </summary>
    private static readonly Guid UserId = Guid.NewGuid();

    /// <summary>
    /// The kinds of the sample request.
    /// </summary>
    public enum SampleKind
    {
        /// <summary>
        /// The first kind.
        /// </summary>
        First,

        /// <summary>
        /// The second kind.
        /// </summary>
        Second,
    }

    [Fact]
    public void Request_values_keep_identifiers_numbers_flags_and_list_sizes_but_no_text()
    {
        var id = Guid.NewGuid();
        var values = RequestValues.Of(new SampleCommand(id, "secret-password", 3, [Guid.NewGuid(), Guid.NewGuid()], true, SampleKind.Second, null));

        Assert.Equal(id, values["Id"]);
        Assert.Equal(3, values["Count"]);
        Assert.True(Assert.IsType<bool>(values["Flag"]));
        Assert.Equal(SampleKind.Second, values["Kind"]);
        Assert.Equal(2, values["Ids.Count"]);
        Assert.True(values.ContainsKey("When"));
        Assert.False(values.ContainsKey("Password"));
        Assert.DoesNotContain(values.Values, static v => v is string);
    }

    [Fact]
    public async Task A_command_that_succeeds_is_logged_at_information_inside_the_scope_of_the_request()
    {
        var logs = new RecordingLoggerFactory();
        var decorator = Decorate<SampleCommand, Result>(_ => Result.Success(), logs);

        await decorator.HandleAsync(Sample(), TestContext.Current.CancellationToken);

        var handled = Assert.Single(logs.Entries, static e => e.Message.Contains("handled", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, handled.Level);
        Assert.Contains("command SampleCommand", handled.Message, StringComparison.Ordinal);
        var scope = Assert.Single(logs.Scopes);
        Assert.Equal("SampleCommand", scope["Request"]);
        Assert.Equal("command", scope["RequestKind"]);
        Assert.Equal(UserId, scope["UserId"]);
        Assert.Contains(logs.Entries, static e => e.Level == LogLevel.Debug && e.Message.StartsWith("Handling command SampleCommand", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, static e => e.Message.Contains("secret-password", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_query_that_succeeds_is_logged_at_debug()
    {
        var logs = new RecordingLoggerFactory();
        var decorator = Decorate<SampleQuery, Result<int>>(_ => 42, logs);

        await decorator.HandleAsync(new SampleQuery(), TestContext.Current.CancellationToken);

        var handled = Assert.Single(logs.Entries, static e => e.Message.Contains("handled", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Debug, handled.Level);
        Assert.Equal("query", Assert.Single(logs.Scopes)["RequestKind"]);
    }

    [Fact]
    public async Task A_refusal_is_a_warning_and_an_ordinary_failure_information_both_with_the_code()
    {
        var refused = new RecordingLoggerFactory();
        await Decorate<SampleCommand, Result>(_ => Error.Forbidden(), refused).HandleAsync(Sample(), TestContext.Current.CancellationToken);
        var missing = new RecordingLoggerFactory();
        await Decorate<SampleCommand, Result>(_ => Error.NotFound(), missing).HandleAsync(Sample(), TestContext.Current.CancellationToken);

        var warning = Assert.Single(refused.Entries, static e => e.Message.Contains("failed", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("Forbidden forbidden", warning.Message, StringComparison.Ordinal);
        var information = Assert.Single(missing.Entries, static e => e.Message.Contains("failed", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, information.Level);
        Assert.Contains("NotFound not_found", information.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_request_that_throws_is_logged_with_the_exception_type_and_the_exception_goes_on()
    {
        var logs = new RecordingLoggerFactory();
        var decorator = Decorate<SampleCommand, Result>(static _ => throw new InvalidOperationException("boom"), logs);

        await Assert.ThrowsAsync<InvalidOperationException>(() => decorator.HandleAsync(Sample(), TestContext.Current.CancellationToken));

        var threw = Assert.Single(logs.Entries, static e => e.Message.Contains("threw", StringComparison.Ordinal));
        Assert.Contains(nameof(InvalidOperationException), threw.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A sample command.
    /// </summary>
    /// <returns>The command.</returns>
    private static SampleCommand Sample() => new(Guid.NewGuid(), "secret-password", 1, [], false, SampleKind.First, DateTimeOffset.UnixEpoch);

    /// <summary>
    /// The logging step over a handler that answers with a function.
    /// </summary>
    /// <typeparam name="TRequest">The request.</typeparam>
    /// <typeparam name="TResponse">The answer.</typeparam>
    /// <param name="answer">The handler's answer.</param>
    /// <param name="logs">Records the log.</param>
    /// <returns>The decorated handler.</returns>
    private static LoggingDecorator<TRequest, TResponse> Decorate<TRequest, TResponse>(Func<TRequest, TResponse> answer, RecordingLoggerFactory logs)
        where TRequest : IRequest<TResponse>
        => new(new Answering<TRequest, TResponse>(answer), logs, new SignedIn(), new OrganizationContext());

    /// <summary>
    /// A command with values of every kind.
    /// </summary>
    /// <param name="Id">An identifier.</param>
    /// <param name="Password">A secret.</param>
    /// <param name="Count">A number.</param>
    /// <param name="Ids">A list.</param>
    /// <param name="Flag">A flag.</param>
    /// <param name="Kind">An enum.</param>
    /// <param name="When">A moment.</param>
    [NoPermission("A request of the tests.")]
    public sealed record SampleCommand(Guid Id, string Password, int Count, IReadOnlyList<Guid> Ids, bool Flag, SampleKind Kind, DateTimeOffset? When)
        : ICommand<Result>;

    /// <summary>
    /// A query.
    /// </summary>
    [NoPermission("A request of the tests.")]
    public sealed record SampleQuery : IQuery<Result<int>>;

    /// <summary>
    /// A handler that answers with a function.
    /// </summary>
    /// <typeparam name="TRequest">The request.</typeparam>
    /// <typeparam name="TResponse">The answer.</typeparam>
    /// <param name="answer">Answers a request.</param>
    private sealed class Answering<TRequest, TResponse>(Func<TRequest, TResponse> answer) : IRequestHandler<TRequest, TResponse>
        where TRequest : IRequest<TResponse>
    {
        /// <inheritdoc />
        public Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken) => Task.FromResult(answer(request));
    }

    /// <summary>
    /// The signed-in user.
    /// </summary>
    private sealed class SignedIn : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => true;

        /// <inheritdoc />
        public Guid? Id => UserId;

        /// <inheritdoc />
        public string? DisplayName => "Тест";

        /// <inheritdoc />
        public string? IpAddress => null;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }

    /// <summary>
    /// A logger factory that records every entry and scope (every level enabled).
    /// </summary>
    private sealed class RecordingLoggerFactory : ILoggerFactory, ILogger
    {
        /// <summary>
        /// Gets the entries: level and formatted message.
        /// </summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        /// <summary>
        /// Gets the scopes that were opened.
        /// </summary>
        public List<IReadOnlyDictionary<string, object?>> Scopes { get; } = [];

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => this;

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            if (state is IReadOnlyDictionary<string, object?> values)
            {
                Scopes.Add(values);
            }
            else if (state is IDictionary<string, object?> dictionary)
            {
                Scopes.Add(dictionary.AsReadOnly());
            }

            return null;
        }

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}
