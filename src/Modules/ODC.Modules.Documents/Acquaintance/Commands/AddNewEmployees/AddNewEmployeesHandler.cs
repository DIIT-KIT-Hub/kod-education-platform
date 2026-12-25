using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.AddNewEmployees;

/// <summary>
/// Expands what the round was chosen by again and adds whoever is not in it. Two requests at once add nobody twice: the
/// second loses its save of the round.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
/// <param name="recipients">Expands the choice.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AddNewEmployeesHandler(
    OrganizationDbContext db,
    AcquaintanceDesk desk,
    AcquaintanceRecipients recipients,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<AddNewEmployeesCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(AddNewEmployeesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindRoundAsync(request.DocumentId, request.RoundId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (document, round) = found.Value;
        if (round.State != AcquaintanceRoundState.Open)
        {
            return AcquaintanceDesk.Closed();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            var people = (await recipients.ExpandAsync(document, ChoicesOf(round), round.RequiresSignature, round.Id, cancellationToken)).People;
            var already = await db.AcquaintanceEntries.CountAsync(e => e.RoundId == round.Id, cancellationToken);
            await recipients.AddAsync(round, people, already, timeProvider.GetUtcNow(), cancellationToken);
            audit.Add(
                AuditActions.AcquaintanceRecipientsAdded,
                nameof(Document),
                document.Id.ToString(),
                string.Create(CultureInfo.InvariantCulture, $"{document.RegistrationNumber}; осіб: {people.Count}"));
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }

    /// <summary>
    /// What the people of a round were chosen by.
    /// </summary>
    /// <param name="round">The round with its sources.</param>
    /// <returns>The choice.</returns>
    internal static List<RecipientChoice> ChoicesOf(AcquaintanceRound round)
        => round.Sources.Select(static s => new RecipientChoice(s.Kind, s.TargetId, s.RoleId, s.WithSubUnits)).ToList();
}
