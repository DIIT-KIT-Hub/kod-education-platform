using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// A retention period and its arithmetic: it runs from 1 January of the year after the one the case was closed in.
/// </summary>
/// <param name="Kind">How the period is set.</param>
/// <param name="Years">The number of years, only for <see cref="CaseRetentionKind.Years"/>.</param>
public sealed record CaseRetention(CaseRetentionKind Kind, int? Years)
{
    /// <summary>
    /// The longest period in years; what is kept longer is kept permanently.
    /// </summary>
    public const int MaxYears = 75;

    /// <summary>
    /// Ensures that the period makes sense.
    /// </summary>
    /// <returns>The period itself.</returns>
    public CaseRetention EnsureValid()
    {
        if (Kind == CaseRetentionKind.Years ? Years is not (>= 1 and <= MaxYears) : Years is not null)
        {
            throw new DomainException(Texts.T("Вкажіть строк зберігання від 1 до {0} років або виберіть інший вид строку.", MaxYears));
        }

        return this;
    }

    /// <summary>
    /// The last day the documents must be kept.
    /// </summary>
    /// <param name="closedYear">The Kyiv year the case was closed in.</param>
    /// <returns>The day, or <see langword="null"/> for a permanent case.</returns>
    public DateOnly? LastDay(int closedYear) => Kind switch
    {
        CaseRetentionKind.Years => new DateOnly(closedYear + Years!.Value, 12, 31),
        CaseRetentionKind.UntilNoLongerNeeded => new DateOnly(closedYear, 12, 31),
        _ => null,
    };
}
