using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Modules.Documents.Substitution.Dtos;
using ODC.Modules.Documents.Substitution.Persistence;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Substitution.Queries.ListAbsences;

/// <summary>
/// Reads the absences that are not over yet.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the absences.</param>
internal sealed class ListAbsencesHandler(OrganizationDbContext db, AbsenceDesk desk) : IRequestHandler<ListAbsencesQuery, Result<MemberAbsencesDto>>
{
    /// <inheritdoc />
    public async Task<Result<MemberAbsencesDto>> HandleAsync(ListAbsencesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var member = request.MemberId;
        if (!await desk.MayManageAsync(member, cancellationToken))
        {
            return AbsenceDesk.NotFound();
        }

        var today = desk.Today;
        var rows = await db.MemberAbsences.AsNoTracking()
            .Include(static a => a.Member)
            .Include(static a => a.Substitute)
            .Where(a => (a.MemberId == member || a.SubstituteId == member) && a.EndedAt == null && a.EndsOn >= today)
            .OrderBy(static a => a.StartsOn)
            .ThenBy(static a => a.Id)
            .ToListAsync(cancellationToken);

        // The note is the absent person's: nobody reads it on the card of their substitute.
        List<AbsenceDto> absences = [.. rows.Where(a => a.MemberId == member).Select(a => Describe(a, a.Note, today))];
        List<AbsenceDto> others = [.. rows.Where(a => a.SubstituteId == member).Select(a => Describe(a, null, today))];
        return new MemberAbsencesDto(absences, others, await desk.CheckRecordingAsync(member, cancellationToken) is null);
    }

    /// <summary>
    /// Describes an absence.
    /// </summary>
    /// <param name="absence">The absence with its people.</param>
    /// <param name="note">The note, when the reader may see it.</param>
    /// <param name="today">Today.</param>
    /// <returns>The description.</returns>
    private static AbsenceDto Describe(MemberAbsence absence, string? note, DateOnly today)
        => new(
            absence.Id,
            new UserRefDto(absence.MemberId, absence.Member!.FullName, absence.Member.PhotoId),
            new UserRefDto(absence.SubstituteId, absence.Substitute!.FullName, absence.Substitute.PhotoId),
            absence.StartsOn,
            absence.EndsOn,
            note,
            absence.StartsOn <= today);
}
