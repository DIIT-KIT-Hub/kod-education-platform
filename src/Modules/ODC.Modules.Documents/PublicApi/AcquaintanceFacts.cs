using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.PublicApi;

/// <summary>
/// Tells the other modules of the rounds of acquaintance.
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class AcquaintanceFacts(OrganizationDbContext db) : IAcquaintanceFacts
{
    /// <inheritdoc />
    public Task<AcquaintanceFactsDto?> GetRoundAsync(Guid roundId, CancellationToken cancellationToken)
    {
        var documents = db.Documents;
        var entries = db.AcquaintanceEntries;
        return db.AcquaintanceRounds.AsNoTracking()
            .Where(r => r.Id == roundId)
            .Join(documents, static r => r.DocumentId, static d => d.Id, (r, d) => new AcquaintanceFactsDto(
                r.Id,
                d.Id,
                d.RegistrationNumber,
                d.Title,
                r.StartedById,
                r.State == AcquaintanceRoundState.Open,
                r.DueAt,
                r.Batches,
                entries.Count(e => e.RoundId == r.Id),
                r.CompletedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetAwaitedAsync(Guid roundId, int batch, DateTimeOffset? addedBefore, CancellationToken cancellationToken)
    {
        var rounds = db.AcquaintanceRounds;
        var waiting = db.AcquaintanceEntries.AsNoTracking()
            .Where(e => e.RoundId == roundId && e.Batch == batch && e.State == AcquaintanceEntryState.Pending)
            .Where(e => rounds.Any(r => r.Id == e.RoundId && r.State == AcquaintanceRoundState.Open));
        if (addedBefore is { } moment)
        {
            waiting = waiting.Where(e => e.AddedAt < moment);
        }

        return await waiting.Select(static e => e.MemberId).ToListAsync(cancellationToken);
    }
}
