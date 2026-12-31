using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// An export being prepared or an import of a file, in the database of the organization it was ordered in. The row is a
/// queue entry, never an authority: the application role of the organization can write it, so who ordered what is taken
/// from the sealed order (<see cref="JobSeals"/>) and compared with the row before anything runs.
/// </summary>
[AuditIgnore]
public sealed class BackgroundJob : Entity
{
    /// <summary>
    /// The longest name of a kind.
    /// </summary>
    public const int KindMaxLength = 64;

    /// <summary>
    /// The longest name of a format.
    /// </summary>
    public const int FormatMaxLength = 16;

    /// <summary>
    /// The longest name of a language.
    /// </summary>
    public const int LanguageMaxLength = 8;

    /// <summary>
    /// The longest name of a file.
    /// </summary>
    public const int FileNameMaxLength = 260;

    /// <summary>
    /// The longest key of a stored file.
    /// </summary>
    public const int StorageKeyMaxLength = 200;

    /// <summary>
    /// The longest media type.
    /// </summary>
    public const int MediaTypeMaxLength = 200;

    /// <summary>
    /// The length of a SHA-256 in hexadecimal.
    /// </summary>
    public const int DigestLength = 64;

    /// <summary>
    /// The longest explanation of a failure.
    /// </summary>
    public const int ErrorMaxLength = 1000;

    /// <summary>
    /// How many times a job is run at most; an attempt that a stop, a maintenance or an unavailable service ended is none.
    /// </summary>
    public const int MaxAttempts = 3;

    /// <summary>
    /// How long a job is tried at most, however many of its attempts did not count.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// Initializes a new instance of the <see cref="BackgroundJob"/> class: an ordered job, due at once.
    /// </summary>
    /// <param name="id">The identifier (the sealed order names it).</param>
    /// <param name="direction">Whether a file is made or read.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="version">The version of the kind the parameters were written by.</param>
    /// <param name="requestedById">The person.</param>
    /// <param name="language">Their language.</param>
    /// <param name="format">The format of an export.</param>
    /// <param name="requestKey">The key the client gave the request, so that a repeated one orders nothing twice.</param>
    /// <param name="parameters">The parameters, encrypted.</param>
    /// <param name="orderSeal">The sealed order.</param>
    /// <param name="now">The moment.</param>
    public BackgroundJob(
        Guid id,
        JobDirection direction,
        string kind,
        int version,
        Guid requestedById,
        string language,
        string? format,
        Guid? requestKey,
        string parameters,
        string orderSeal,
        DateTimeOffset now)
    {
        Id = id;
        Direction = direction;
        Lane = direction == JobDirection.Import ? JobLane.Imports : JobLane.Exports;
        Kind = kind;
        ParametersVersion = version;
        RequestedById = requestedById;
        Language = language;
        Format = format;
        RequestKey = requestKey;
        Parameters = parameters;
        OrderSeal = orderSeal;
        CreatedAt = now;
        NextAttemptAt = now;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="BackgroundJob"/> class for EF Core.
    /// </summary>
    private BackgroundJob()
    {
    }

    /// <summary>
    /// Gets whether a file is made or read.
    /// </summary>
    public JobDirection Direction { get; private set; }

    /// <summary>
    /// Gets the lane it waits in.
    /// </summary>
    public JobLane Lane { get; private set; }

    /// <summary>
    /// Gets the kind (<see cref="JobKinds"/>).
    /// </summary>
    public string Kind { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the state.
    /// </summary>
    public JobState State { get; private set; }

    /// <summary>
    /// Gets the format of an export.
    /// </summary>
    public string? Format { get; private set; }

    /// <summary>
    /// Gets the person who ordered it (a member of the organization).
    /// </summary>
    public Guid RequestedById { get; private set; }

    /// <summary>
    /// Gets the language of the person as they ordered it.
    /// </summary>
    public string Language { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the version of the kind the parameters were written by; a worker of another one does not run them.
    /// </summary>
    public int ParametersVersion { get; private set; }

    /// <summary>
    /// Gets the query of the export or the choices of the import, encrypted; empty once the job ended.
    /// </summary>
    public string Parameters { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the key the client gave its request.
    /// </summary>
    public Guid? RequestKey { get; private set; }

    /// <summary>
    /// Gets the sealed digest of what that request asked for: the key given with another request is refused, also once the job
    /// ended.
    /// </summary>
    public string? RequestSeal { get; private set; }

    /// <summary>
    /// Gets the sealed order; empty once the job ended.
    /// </summary>
    public string OrderSeal { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the sealed confirmation of an import.
    /// </summary>
    public string? ConfirmationSeal { get; private set; }

    /// <summary>
    /// Gets the seal of the prepared file: whose it is and with which rights it was made.
    /// </summary>
    public string? ResultSeal { get; private set; }

    /// <summary>
    /// Gets how many attempts count (the one under way too).
    /// </summary>
    public int Attempts { get; private set; }

    /// <summary>
    /// Gets how many attempts in a row were put off without counting.
    /// </summary>
    public int Postponed { get; private set; }

    /// <summary>
    /// Gets when it is due, by the clock of the database.
    /// </summary>
    public DateTimeOffset NextAttemptAt { get; private set; }

    /// <summary>
    /// Gets what fences the attempt under way: only the worker that holds it may end it.
    /// </summary>
    public Guid? LeaseToken { get; private set; }

    /// <summary>
    /// Gets until when the attempt under way is believed to be alive.
    /// </summary>
    public DateTimeOffset? LeasedUntil { get; private set; }

    /// <summary>
    /// Gets when the person gave up a job that was running.
    /// </summary>
    public DateTimeOffset? CancelRequestedAt { get; private set; }

    /// <summary>
    /// Gets when the person confirmed the import.
    /// </summary>
    public DateTimeOffset? ConfirmedAt { get; private set; }

    /// <summary>
    /// Gets the key of the given file.
    /// </summary>
    public string? SourceStorageKey { get; private set; }

    /// <summary>
    /// Gets the name of the given file.
    /// </summary>
    public string? SourceName { get; private set; }

    /// <summary>
    /// Gets the size of the given file.
    /// </summary>
    public long? SourceSize { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the given file.
    /// </summary>
    public string? SourceSha256 { get; private set; }

    /// <summary>
    /// Gets the key of the prepared file.
    /// </summary>
    public string? ResultStorageKey { get; private set; }

    /// <summary>
    /// Gets the name of the prepared file.
    /// </summary>
    public string? ResultName { get; private set; }

    /// <summary>
    /// Gets the media type of the prepared file.
    /// </summary>
    public string? ResultType { get; private set; }

    /// <summary>
    /// Gets the size of the prepared file.
    /// </summary>
    public long? ResultSize { get; private set; }

    /// <summary>
    /// Gets what the import did or would do, encrypted: it names people.
    /// </summary>
    public string? Report { get; private set; }

    /// <summary>
    /// Gets how many problems the report names, for the list; what decides is the report itself.
    /// </summary>
    public int ProblemCount { get; private set; }

    /// <summary>
    /// Gets why it failed, in the language of the person.
    /// </summary>
    public string? Error { get; private set; }

    /// <summary>
    /// Gets when it was ordered.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets when its first attempt began.
    /// </summary>
#pragma warning disable S1144 // Entity Framework reads the column into it; the claim writes it by one statement.
    public DateTimeOffset? StartedAt { get; private set; }
#pragma warning restore S1144

    /// <summary>
    /// Gets when it ended.
    /// </summary>
    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>
    /// Gets when its file or its report is deleted.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    /// <summary>
    /// Gets when its owner saw how it ended; until then the menu counts it.
    /// </summary>
#pragma warning disable S1144 // Entity Framework reads the column into it; one statement writes it for several jobs.
    public DateTimeOffset? SeenAt { get; private set; }
#pragma warning restore S1144

    /// <summary>
    /// Gets a value indicating whether an import is being saved (or waits for that): it can no longer be given up.
    /// </summary>
    public bool IsApplying => Direction == JobDirection.Import && ConfirmedAt is not null && State is JobState.Queued or JobState.Running;

    /// <summary>
    /// Gets a value indicating whether the person gave up what the attempt under way does; an import being saved cannot be.
    /// </summary>
    public bool IsGivenUp => CancelRequestedAt is not null && !IsApplying;

    /// <summary>
    /// Gets a value indicating whether the job still has something to do.
    /// </summary>
    public bool IsUnfinished => State is JobState.Queued or JobState.Running or JobState.AwaitingConfirmation;

    /// <summary>
    /// Keeps what the request that ordered the job asked for.
    /// </summary>
    /// <param name="seal">The sealed digest.</param>
    public void Remember(string seal) => RequestSeal = seal;

    /// <summary>
    /// Names the given file.
    /// </summary>
    /// <param name="blob">The stored file.</param>
    /// <param name="name">Its name.</param>
    public void TakeSource(StoredBlob blob, string name)
    {
        ArgumentNullException.ThrowIfNull(blob);
        SourceStorageKey = blob.StorageKey;
        SourceSize = blob.Size;
        SourceSha256 = blob.Sha256;
        SourceName = name;
    }

    /// <summary>
    /// Ends the check of a file: the person reads the report and confirms the import, or gives another file.
    /// </summary>
    /// <param name="report">The report, encrypted.</param>
    /// <param name="problems">How many problems it names.</param>
    /// <param name="now">The moment.</param>
    /// <param name="expiresAt">Until when the import waits.</param>
    public void Checked(string report, int problems, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        ReleaseLease();
        State = JobState.AwaitingConfirmation;
        Report = report;
        ProblemCount = problems;
        ConfirmedAt = null;
        ConfirmationSeal = null;
        FinishedAt = now;
        ExpiresAt = expiresAt;
    }

    /// <summary>
    /// Confirms a checked import: it is queued again, to be saved.
    /// </summary>
    /// <param name="seal">The sealed confirmation.</param>
    /// <param name="now">The moment.</param>
    public void Confirm(string seal, DateTimeOffset now)
    {
        if (State != JobState.AwaitingConfirmation)
        {
            throw new InvalidOperationException("Only a checked import is confirmed.");
        }

        State = JobState.Queued;
        ConfirmationSeal = seal;
        ConfirmedAt = now;
        CancelRequestedAt = null;
        NextAttemptAt = now;
        Attempts = 0;
        Postponed = 0;
        FinishedAt = null;
        ExpiresAt = null;
        SeenAt = null;
    }

    /// <summary>
    /// Ends an import that was saved; its report stays readable for a while.
    /// </summary>
    /// <param name="report">The report, encrypted.</param>
    /// <param name="problems">How many problems it names.</param>
    /// <param name="now">The moment.</param>
    /// <param name="expiresAt">When the report is deleted.</param>
    public void Applied(string report, int problems, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        End(JobState.Succeeded, now);
        Report = report;
        ProblemCount = problems;
        ExpiresAt = expiresAt;
    }

    /// <summary>
    /// Ends an export with its file.
    /// </summary>
    /// <param name="blob">The stored file.</param>
    /// <param name="name">Its name.</param>
    /// <param name="mediaType">Its media type.</param>
    /// <param name="seal">The seal of the file.</param>
    /// <param name="now">The moment.</param>
    /// <param name="expiresAt">When the file is deleted.</param>
    public void Prepared(StoredBlob blob, string name, string mediaType, string seal, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(blob);
        End(JobState.Succeeded, now);
        ResultStorageKey = blob.StorageKey;
        ResultSize = blob.Size;
        ResultName = name;
        ResultType = mediaType;
        ResultSeal = seal;
        ExpiresAt = expiresAt;
    }

    /// <summary>
    /// Ends a job that cannot be done.
    /// </summary>
    /// <param name="error">Why, for the person.</param>
    /// <param name="now">The moment.</param>
    public void Fail(string error, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(error);
        End(JobState.Failed, now);
        Report = null;
        Error = error.Length > ErrorMaxLength ? error[..ErrorMaxLength] : error;
    }

    /// <summary>
    /// Ends a job its owner gave up.
    /// </summary>
    /// <param name="now">The moment.</param>
    public void Cancel(DateTimeOffset now)
    {
        End(JobState.Cancelled, now);
        Report = null;
        ExpiresAt = null;
    }

    /// <summary>
    /// Asks the worker that runs the job to give it up.
    /// </summary>
    /// <param name="now">The moment.</param>
    public void RequestCancellation(DateTimeOffset now) => CancelRequestedAt ??= now;

    /// <summary>
    /// Takes the file of a finished export or the report of a finished import away before its time; that an import was
    /// saved stays.
    /// </summary>
    public void Expire()
    {
        if (Direction == JobDirection.Export || State != JobState.Succeeded)
        {
            State = JobState.Expired;
        }

        Report = null;
        ResultSeal = null;
        ExpiresAt = null;
    }

    /// <summary>
    /// Puts an attempt off: it failed for a passing reason, or never came to an end.
    /// </summary>
    /// <param name="dueAt">When it is tried again.</param>
    /// <param name="counts">Whether the attempt counts among the few a job has.</param>
    public void TryAgain(DateTimeOffset dueAt, bool counts)
    {
        ReleaseLease();
        State = JobState.Queued;
        NextAttemptAt = dueAt;
        if (counts)
        {
            Postponed = 0;
        }
        else
        {
            Attempts = Math.Max(0, Attempts - 1);
            Postponed++;
        }
    }

    /// <summary>
    /// Puts an export that turned out to be long over to the lane of such ones. The attempt that found it out does not count.
    /// </summary>
    /// <param name="now">The moment.</param>
    public void MoveToLargeLane(DateTimeOffset now)
    {
        if (Lane != JobLane.Exports)
        {
            throw new InvalidOperationException("Only an export of the quick lane goes over to the large one.");
        }

        ReleaseLease();
        State = JobState.Queued;
        Lane = JobLane.LargeExports;
        NextAttemptAt = now;
        Attempts = Math.Max(0, Attempts - 1);
        Postponed = 0;
    }

    /// <summary>
    /// Tells the other modules how the job ended, with the save that ends it.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    public void Announce(JobOutcome outcome) => Raise(new JobFinished(Id, RequestedById, Direction, Kind, outcome));

    /// <summary>
    /// Ends the job: nothing of what it was asked to do is kept any longer.
    /// </summary>
    /// <param name="state">The state it ends in.</param>
    /// <param name="now">The moment.</param>
    private void End(JobState state, DateTimeOffset now)
    {
        ReleaseLease();
        State = state;
        Parameters = string.Empty;
        OrderSeal = string.Empty;
        ConfirmationSeal = null;
        FinishedAt = now;
    }

    /// <summary>
    /// Gives the lease back.
    /// </summary>
    private void ReleaseLease()
    {
        LeaseToken = null;
        LeasedUntil = null;
    }
}
