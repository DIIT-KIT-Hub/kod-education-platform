using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// What the deadline of an appeal is counted from.
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="ReceivedOn">The Kyiv day it was received.</param>
/// <param name="ReceivedAt">The moment it was received: an urgent request is counted in hours.</param>
/// <param name="IsSimple">Whether an appeal needs no additional study.</param>
/// <param name="IsUrgent">Whether a request for information is urgent.</param>
public sealed record AppealTerms(AppealKind Kind, DateOnly ReceivedOn, DateTimeOffset? ReceivedAt = null, bool IsSimple = false, bool IsUrgent = false)
{
    /// <summary>
    /// How long before its registration an appeal may have been received, in days: anything earlier is a slip of the pen.
    /// </summary>
    public const int MaxDaysBefore = 366;

    /// <summary>
    /// Gets a value indicating whether it is a request for public information.
    /// </summary>
    public bool IsInformationRequest => Kind == AppealKind.InformationRequest;

    /// <summary>
    /// Refuses terms that do not belong together.
    /// </summary>
    /// <param name="registeredOn">The Kyiv day of the registration.</param>
    /// <exception cref="DomainException">The terms contradict each other or the registration.</exception>
    public void Check(DateOnly registeredOn)
    {
        if (ReceivedOn > registeredOn || ReceivedOn < registeredOn.AddDays(-MaxDaysBefore))
        {
            throw new DomainException(Texts.T("Перевірте дату надходження: вона не може бути пізнішою за сьогодні або ранішою, ніж рік тому."));
        }

        if (IsSimple && IsInformationRequest)
        {
            throw new DomainException(Texts.T("Скорочений строк без додаткового вивчення не стосується запитів на інформацію."));
        }

        if (IsUrgent && !IsInformationRequest)
        {
            throw new DomainException(Texts.T("Терміновим може бути лише запит на інформацію."));
        }

        if (IsUrgent && ReceivedAt is null)
        {
            throw new DomainException(Texts.T("Для термінового запиту вкажіть час надходження: його строк рахується в годинах."));
        }
    }
}
