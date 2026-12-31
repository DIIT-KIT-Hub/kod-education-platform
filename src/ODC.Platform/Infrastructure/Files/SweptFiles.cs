using ODC.Platform.Shared.Files;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// The stored files of one kind, for the walk that deletes those nobody names (<see cref="OrphanSweep"/>).
/// </summary>
/// <param name="Kind">What they are: a storage category, or <c>media</c>.</param>
/// <param name="List">Lists them in an order that stays the same, after a given one (null: from the first).</param>
/// <param name="FindNamed">Finds which of them a row names.</param>
/// <param name="Delete">Deletes one; a missing one is no failure.</param>
internal sealed record SweptFiles(
    string Kind,
    Func<string?, CancellationToken, IAsyncEnumerable<ListedFile>> List,
    Func<IReadOnlyList<string>, CancellationToken, Task<IReadOnlySet<string>>> FindNamed,
    Func<string, CancellationToken, Task> Delete)
{
    /// <summary>
    /// Gets how old a file without a row must be to be deleted.
    /// </summary>
    public TimeSpan Grace { get; init; } = OrphanSweep.Grace;

    /// <summary>
    /// Gets what is done before the first row is asked for (<see cref="IStoredFileReferences.PrepareAsync"/>).
    /// </summary>
    public Func<DateTimeOffset, CancellationToken, Task> Prepare { get; init; } = static (_, _) => Task.CompletedTask;
}
