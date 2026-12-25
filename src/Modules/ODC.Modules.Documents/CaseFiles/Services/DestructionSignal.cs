namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// The organizations whose act of destruction was just begun (singleton, in the memory of this server): it only makes the
/// work prompt, since every round finds the acts being carried out by itself.
/// </summary>
internal sealed class DestructionSignal : IDisposable
{
    /// <summary>
    /// The organizations.
    /// </summary>
    private readonly HashSet<Guid> _organizations = [];

    /// <summary>
    /// Guards <see cref="_organizations"/>.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// Wakes the service: at most one sign waits.
    /// </summary>
    private readonly SemaphoreSlim _sign = new(0, 1);

    /// <summary>
    /// Asks to carry out the acts of an organization now.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    public void Request(Guid organizationId)
    {
        lock (_gate)
        {
            _ = _organizations.Add(organizationId);
            if (_sign.CurrentCount == 0)
            {
                _ = _sign.Release();
            }
        }
    }

    /// <summary>
    /// Waits until an organization is asked for.
    /// </summary>
    /// <param name="longest">The longest wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations asked for, or none after the whole wait.</returns>
    public async Task<IReadOnlySet<Guid>> WaitAsync(TimeSpan longest, CancellationToken cancellationToken)
    {
        _ = await _sign.WaitAsync(longest, cancellationToken);
        lock (_gate)
        {
            var asked = _organizations.ToHashSet();
            _organizations.Clear();
            return asked;
        }
    }

    /// <inheritdoc />
    public void Dispose() => _sign.Dispose();
}
