using System.Globalization;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Why a stage was skipped, in words: what the document said against what the condition asks, e.g. «Сума 80 000 ≤ 100 000». No person is
/// named.
/// </summary>
internal static class SkippedStageText
{
    /// <summary>
    /// The words of the audit trail, whose details are never translated.
    /// </summary>
    private static readonly Words OfTrail = new("Підрозділ", "Вид документа", "Сума договору", "Так", "Ні", CultureInfo.GetCultureInfo("uk-UA"));

    /// <summary>
    /// The skipped stages as the audit entry of a sending goes on with them.
    /// </summary>
    /// <param name="conditional">The conditional stages of the document.</param>
    /// <returns>The text, empty when nothing was skipped.</returns>
    public static string InTrail(IReadOnlyList<ConditionalStage> conditional)
    {
        ArgumentNullException.ThrowIfNull(conditional);
        var skipped = conditional
            .Where(static s => s.Skipped is not null)
            .Select(static s => $"{s.Stage.ToString(CultureInfo.InvariantCulture)} — {Describe(s.Skipped!, OfTrail)}")
            .ToList();
        return skipped.Count == 0 ? string.Empty : $"; пропущено етапи: {string.Join("; ", skipped)}";
    }

    /// <summary>
    /// Why a stage was skipped, in the language of the interface.
    /// </summary>
    /// <param name="stage">The stage.</param>
    /// <returns>The text.</returns>
    public static string Describe(SkippedStage stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        var words = new Words(
            Texts.T("Підрозділ"),
            Texts.T("Вид документа"),
            Texts.T("Сума договору"),
            Texts.In("document-field", "Так"),
            Texts.In("document-field", "Ні"),
            CultureInfo.CurrentCulture);
        return Describe(stage, words);
    }

    /// <summary>
    /// The positions and groups of a stage with the conditions the document did not meet.
    /// </summary>
    /// <param name="stage">The stage.</param>
    /// <param name="words">The words of the text.</param>
    /// <returns>The text.</returns>
    private static string Describe(SkippedStage stage, Words words)
    {
        var addressees = stage.Places.Select(static p => p.Address?.Name).OfType<string>().Select(static n => $"«{n}»").ToList();
        var reasons = string.Join(", ", stage.Reasons.Select(r => Describe(r, words)));
        return addressees.Count == 0 ? reasons : $"{string.Join(", ", addressees)}: {reasons}";
    }

    /// <summary>
    /// One condition a document did not meet.
    /// </summary>
    /// <param name="reason">The condition with the value seen.</param>
    /// <param name="words">The words of the text.</param>
    /// <returns>The text.</returns>
    private static string Describe(SkipReason reason, Words words)
    {
        var condition = reason.Condition;
        var label = condition.Field switch
        {
            StageConditions.UnitField => words.Unit,
            StageConditions.TypeField => words.Type,
            StageConditions.AmountField => words.Amount,
            _ => condition.Label,
        };
        if (condition.Operator is StageConditionOperator.IsTrue or StageConditionOperator.IsFalse)
        {
            return $"{label}: {(reason.Seen == "true" ? words.Yes : words.No)}";
        }

        // The condition was not met, so the sign is the opposite one.
        var sign = condition.Operator switch
        {
            StageConditionOperator.GreaterThan => "≤",
            StageConditionOperator.GreaterOrEqual => "<",
            StageConditionOperator.LessThan => "≥",
            StageConditionOperator.NotEqual => "=",
            _ => "≠",
        };
        var isNumber = condition.Field == StageConditions.AmountField || (condition.Names.Count == 0 && IsCompared(condition.Operator));
        var values = condition.Names.Count > 0 ? condition.Names : condition.Values;
        return $"{label} {Format(reason.Seen, isNumber, words)} {sign} {string.Join(", ", values.Select(v => Format(v, isNumber, words)))}";
    }

    /// <summary>
    /// Whether an operator compares only numbers.
    /// </summary>
    /// <param name="comparison">The operator.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsCompared(StageConditionOperator comparison)
        => comparison is StageConditionOperator.GreaterThan or StageConditionOperator.GreaterOrEqual or StageConditionOperator.LessThan;

    /// <summary>
    /// A value as people read it.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="isNumber">Whether it is a number.</param>
    /// <param name="words">The words of the text.</param>
    /// <returns>The value.</returns>
    private static string Format(string value, bool isNumber, Words words)
        => isNumber && decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number.ToString("#,##0.############################", words.Culture)
            : value;

    /// <summary>
    /// The words of a text in one language.
    /// </summary>
    /// <param name="Unit">What the unit is called.</param>
    /// <param name="Type">What the type is called.</param>
    /// <param name="Amount">What the amount of a contract is called.</param>
    /// <param name="Yes">A flag that is set.</param>
    /// <param name="No">A flag that is not set.</param>
    /// <param name="Culture">How numbers are written.</param>
    private sealed record Words(string Unit, string Type, string Amount, string Yes, string No, CultureInfo Culture);
}
