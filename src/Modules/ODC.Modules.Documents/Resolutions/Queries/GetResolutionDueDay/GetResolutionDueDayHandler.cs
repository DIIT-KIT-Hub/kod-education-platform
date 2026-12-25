using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.GetResolutionDueDay;

/// <summary>
/// Counts the day by the very rule a new resolution and a moved last day are saved by. A guest gives no resolutions and
/// learns nothing of the organization's working days.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetResolutionDueDayHandler(ResolutionDesk desk, DocumentVisibility visibility, TimeProvider timeProvider)
    : IRequestHandler<GetResolutionDueDayQuery, Result<ResolutionDueDayDto>>
{
    /// <inheritdoc />
    public async Task<Result<ResolutionDueDayDto>> HandleAsync(GetResolutionDueDayQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (visibility.IsGuest)
        {
            return DocumentRegister.NotForGuests();
        }

        var (day, refusal) = await desk.FindDueAsync(null, request.WorkingDays, timeProvider.GetUtcNow(), cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        return day is { } found
            ? new ResolutionDueDayDto(found)
            : Error.Validation(Texts.T("Вкажіть новий строк."), ResolutionDesk.DueErrorCode);
    }
}
