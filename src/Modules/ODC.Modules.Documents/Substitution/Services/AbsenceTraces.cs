using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Substitution.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Documents.Substitution.Services;

/// <summary>
/// What goes with an erased person: the notes of their absences, which may tell of their health, and of the absences they
/// stood in for, which may name them. The days and the people stay, since the routes were decided by them.
/// </summary>
internal sealed class AbsenceTraces : IMemberTraces
{
    /// <inheritdoc />
    public async Task ForgetAsync(OrganizationDbContext organization, IReadOnlyCollection<Guid> members, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(members);
        var absences = await organization.MemberAbsences
            .Where(a => a.Note != null && (members.Contains(a.MemberId) || members.Contains(a.SubstituteId)))
            .ToListAsync(cancellationToken);
        foreach (var absence in absences)
        {
            absence.ForgetNote();
        }
    }
}
