namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Remembers what the providers tell of themselves (<see cref="SsoMetadata"/>), per server: a day; a provider that does not
/// answer is asked again after a pause, and a key nobody knows makes the cabinet ask at most once a minute, so nobody makes
/// the server call a provider as often as they like. Of parallel requests one asks and the others wait for it.
/// </summary>
/// <param name="client">Calls the providers.</param>
/// <param name="time">The clock.</param>
internal sealed class SsoDirectory(SsoClient client, TimeProvider time)
{
    /// <summary>
    /// How long the metadata are used.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// The shortest time between two readings because of an unknown key.
    /// </summary>
    public static readonly TimeSpan RefreshPause = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The pause after a reading that failed.
    /// </summary>
    public static readonly TimeSpan FailurePause = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The most issuers remembered: those of the providers, and a few former ones.
    /// </summary>
    private const int MaxEntries = 50;

    /// <summary>
    /// Guards the entries.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// What is remembered, by the issuer.
    /// </summary>
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>
    /// The metadata of a provider.
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The metadata, or <see langword="null"/> while the provider does not answer.</returns>
    public Task<SsoMetadata?> FindAsync(string issuer, CancellationToken cancellationToken) => GetAsync(issuer, SsoReading.WhenOld, cancellationToken);

    /// <summary>
    /// The metadata of a provider whose token names a key they do not hold: read again, unless they were a minute ago.
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The metadata, or <see langword="null"/>.</returns>
    public Task<SsoMetadata?> RefreshAsync(string issuer, CancellationToken cancellationToken) => GetAsync(issuer, SsoReading.UnknownKey, cancellationToken);

    /// <summary>
    /// Asks a provider now, for the administrator who sets it up.
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it answered with metadata the cabinet can use.</returns>
    public async Task<bool> CheckAsync(string issuer, CancellationToken cancellationToken) => await GetAsync(issuer, SsoReading.Now, cancellationToken) is not null;

    /// <summary>
    /// Takes the metadata remembered, or reads them.
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <param name="reading">When to read them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The metadata, or <see langword="null"/>.</returns>
    private Task<SsoMetadata?> GetAsync(string issuer, SsoReading reading, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        lock (_gate)
        {
            if (!_entries.TryGetValue(issuer, out var entry))
            {
                if (_entries.Count >= MaxEntries)
                {
                    _entries.Clear();
                }

                entry = new Entry();
                _entries[issuer] = entry;
            }

            if (entry.Reading is null)
            {
                var known = now - entry.ReadAt < Lifetime ? entry.Metadata : null;
                if (known is not null && reading == SsoReading.WhenOld)
                {
                    return Task.FromResult<SsoMetadata?>(known);
                }

                if (reading != SsoReading.Now && now - entry.TriedAt < (known is null ? FailurePause : RefreshPause))
                {
                    return Task.FromResult(known);
                }

                // Not cancelled with the request that asks: the others wait for the same answer, and a request that is given
                // up at once would leave the provider unasked for the whole pause. The client has a deadline of its own.
                entry.TriedAt = now;
                entry.Reading = Task.Run(() => ReadAsync(issuer, entry), CancellationToken.None);
            }

            return entry.Reading.WaitAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Asks the provider and remembers its answer; one that fails leaves what is known until it is a day old.
    /// </summary>
    /// <param name="issuer">The issuer.</param>
    /// <param name="entry">Where to remember it.</param>
    /// <returns>The metadata, or <see langword="null"/> when it did not answer.</returns>
    private async Task<SsoMetadata?> ReadAsync(string issuer, Entry entry)
    {
        SsoMetadata? read = null;
        try
        {
            read = await client.ReadMetadataAsync(issuer, CancellationToken.None);
            return read;
        }
        finally
        {
            lock (_gate)
            {
                if (read is not null)
                {
                    entry.Metadata = read;
                    entry.ReadAt = time.GetUtcNow();
                }

                entry.Reading = null;
            }
        }
    }

    /// <summary>
    /// What is remembered of an issuer.
    /// </summary>
    private sealed class Entry
    {
        /// <summary>Gets or sets the metadata read last.</summary>
        public SsoMetadata? Metadata { get; set; }

        /// <summary>Gets or sets when they were read.</summary>
        public DateTimeOffset ReadAt { get; set; }

        /// <summary>Gets or sets when the provider was asked last.</summary>
        public DateTimeOffset TriedAt { get; set; }

        /// <summary>Gets or sets the reading under way.</summary>
        public Task<SsoMetadata?>? Reading { get; set; }
    }
}
