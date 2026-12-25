using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.FindAppealDuplicates;

/// <summary>
/// Compares names and subjects by their letters and digits alone, among the appeals the user manages: an appeal of another
/// unit is not told of.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class FindAppealDuplicatesHandler(OrganizationDbContext db, AppealDesk desk, TimeProvider timeProvider)
    : IRequestHandler<FindAppealDuplicatesQuery, Result<IReadOnlyList<AppealDuplicateDto>>>
{
    /// <summary>
    /// The most appeals of one applicant that are compared, the latest ones.
    /// </summary>
    private const int MaxCompared = 200;

    /// <summary>
    /// The most appeals the hint names.
    /// </summary>
    private const int MaxShown = 5;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<AppealDuplicateDto>>> HandleAsync(FindAppealDuplicatesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = DocumentRegistration.KeyOf(request.ApplicantName);
        var subject = DocumentRegistration.KeyOf(request.Subject);
        if (name is null || subject is null || await desk.GetReaderAsync(cancellationToken) is not { ManagesAny: true } reader)
        {
            return Result<IReadOnlyList<AppealDuplicateDto>>.Success([]);
        }

        var since = DeadlineRules.DayOf(timeProvider.GetUtcNow()).AddYears(-1);
        var appeals = db.Appeals.AsNoTracking().Where(a => a.ApplicantKey == name && a.RegisteredOn >= since);
        if (reader.Managed is { } managed)
        {
            List<Guid> units = [.. managed];
            appeals = appeals.Where(a => units.Contains(a.RegistrationUnitId) || units.Contains(a.ResponsibleUnitId));
        }

        var found = await appeals
            .OrderByDescending(static a => a.RegisteredAt)
            .Take(MaxCompared)
            .Select(static a => new { a.Id, a.Index, a.RegisteredOn, a.State, a.Subject })
            .ToListAsync(cancellationToken);
        return Result<IReadOnlyList<AppealDuplicateDto>>.Success(
        [
            .. found
                .Where(a => string.Equals(DocumentRegistration.KeyOf(a.Subject), subject, StringComparison.Ordinal))
                .Take(MaxShown)
                .Select(static a => new AppealDuplicateDto(a.Id, a.Index, a.RegisteredOn, a.State)),
        ]);
    }
}
