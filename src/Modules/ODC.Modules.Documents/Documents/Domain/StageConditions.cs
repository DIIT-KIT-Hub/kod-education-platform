using System.Globalization;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// The rules of conditional stages (the neighbour of <see cref="RouteRules"/>): what a condition may say, and which stages a
/// document goes along. They are decided once, as the document is sent; what is not known yet never leaves a stage out.
/// </summary>
public static class StageConditions
{
    /// <summary>
    /// The unit of the document, the units below the named one included.
    /// </summary>
    public const string UnitField = "$unit";

    /// <summary>
    /// The type of the document.
    /// </summary>
    public const string TypeField = "$type";

    /// <summary>
    /// The amount of the contract in hryvnias.
    /// </summary>
    public const string AmountField = "$amount";

    /// <summary>
    /// How many conditions a stage may have.
    /// </summary>
    public const int MaxPerStage = 3;

    /// <summary>
    /// How many values a condition may name.
    /// </summary>
    public const int MaxValues = 50;

    /// <summary>
    /// The most characters of a value.
    /// </summary>
    public const int ValueMaxLength = DocumentFields.OptionMaxLength;

    /// <summary>
    /// The most characters of a written number.
    /// </summary>
    private const int NumberMaxLength = 28;

    /// <summary>
    /// Whether a condition can be read only for a certain type: it asks of an own field or of the amount of a contract.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <returns><see langword="false"/> for the unit and the type.</returns>
    public static bool NeedsType(StageCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return condition.Field is not (UnitField or TypeField);
    }

    /// <summary>
    /// The types of documents a condition asks for by themselves.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <returns>The types; none for a condition on anything else.</returns>
    public static IEnumerable<Guid> TypesOf(StageCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return condition.Field == TypeField
            ? condition.Values.Select(static v => Guid.TryParse(v, out var id) ? id : Guid.Empty).Where(static id => id != Guid.Empty)
            : [];
    }

    /// <summary>
    /// Checks a condition against what its field holds and brings its values to their written form.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="kind">What the field holds: a number for the amount, a choice for the unit and the type.</param>
    /// <param name="label">What the field is called.</param>
    /// <returns>The condition to keep.</returns>
    internal static StageCondition Read(StageCondition condition, DocumentFieldKind kind, string label)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var values = condition.Values.Select(static v => v.Trim()).Where(static v => v.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (!OperatorsOf(kind).Contains(condition.Operator))
        {
            throw new DomainException(Texts.T("Поле «{0}» не можна порівняти так в умові етапу.", label));
        }

        var (least, most) = condition.Operator switch
        {
            StageConditionOperator.IsTrue or StageConditionOperator.IsFalse => (0, 0),
            StageConditionOperator.In => (1, MaxValues),
            _ => (1, 1),
        };
        if (values.Count < least || values.Count > most || values.Exists(static v => v.Length > ValueMaxLength))
        {
            throw new DomainException(Texts.T("Вкажіть, з чим порівняти поле «{0}» в умові етапу.", label));
        }

        return condition with { Values = kind == DocumentFieldKind.Number ? [ReadNumber(values[0], label)] : values };
    }

    /// <summary>
    /// The stages with conditions of a route as its author wrote it: all of them are on the route.
    /// </summary>
    /// <param name="stages">The stages; those without participants are left out, as <see cref="RouteRules.Lay"/> does.</param>
    /// <returns>The conditional ones.</returns>
    internal static IReadOnlyList<ConditionalStage> Of(IReadOnlyList<RouteStage> stages)
    {
        var conditional = new List<ConditionalStage>();
        var number = 0;
        foreach (var stage in Standing(stages))
        {
            number++;
            if (stage.Conditions is not { Count: > 0 } conditions)
            {
                continue;
            }

            if (conditions.Count > MaxPerStage)
            {
                throw new DomainException(Texts.T("Етап може мати не більше {0} умов.", MaxPerStage));
            }

            // Their data belongs to one document, and a skipped stage would have to keep it.
            if (stage.Participants.Any(static p => p.Invitee is not null))
            {
                throw new DomainException(Texts.T("На етапі з умовою не може бути зовнішніх підписантів. Додайте їх на окремий етап."));
            }

            conditional.Add(new ConditionalStage(number, conditions));
        }

        return conditional;
    }

    /// <summary>
    /// Decides which stages a document goes along.
    /// </summary>
    /// <param name="stages">The whole route.</param>
    /// <param name="facts">What the document says.</param>
    /// <returns>The route with the skipped stages apart.</returns>
    /// <exception cref="DomainException">A field a condition asks of is empty, or nobody is left to act.</exception>
    internal static RouteDecision Decide(IReadOnlyList<RouteStage> stages, RouteFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var written = Standing(stages);
        var conditional = Of(written).ToDictionary(static c => c.Stage);
        var included = new List<RouteStage>();
        for (var i = 0; i < written.Count; i++)
        {
            var stage = written[i];
            if (!conditional.TryGetValue(i + 1, out var mark))
            {
                included.Add(stage);
                continue;
            }

            var reasons = mark.Conditions.Select(condition => Judge(condition, i + 1, facts)).OfType<SkipReason>().ToList();
            if (reasons.Count == 0)
            {
                included.Add(stage);
                continue;
            }

            List<SkippedPlace> places = [.. stage.Participants.Select(static p => new SkippedPlace(p.UserId, p.Role, p.Address))];
            conditional[i + 1] = mark with { Skipped = new SkippedStage(places, stage.DaysLimit, reasons) };
        }

        if (included.Count < written.Count && !included.Exists(static s => s.Participants.Any(static p => RouteRules.IsBlocking(p.Role))))
        {
            throw new DomainException(Texts.T("За умовами маршруту пропущено всі етапи, на яких хтось діє. Додайте етап без умови або позначте потрібний етап «Завжди включати»."));
        }

        return new RouteDecision(included, [.. conditional.Values.OrderBy(static c => c.Stage)]);
    }

    /// <summary>
    /// Puts the skipped stages back in their places.
    /// </summary>
    /// <param name="steps">The steps of the route in order.</param>
    /// <param name="conditional">Its conditional stages.</param>
    /// <returns>The whole route, as its author wrote it.</returns>
    internal static IReadOnlyList<RouteStage> Unfold(IReadOnlyList<RouteStep> steps, IReadOnlyList<ConditionalStage> conditional)
    {
        var present = new Queue<RouteStage>(steps
            .GroupBy(static s => s.Stage)
            .OrderBy(static g => g.Key)
            .Select(static g => new RouteStage([.. g.OrderBy(static s => s.Order).Select(static s => new RouteParticipant(s.UserId, s.Role, s.Address, s.Invitee))], g.First().DaysLimit)));
        var marks = conditional.ToDictionary(static c => c.Stage);
        var stages = new List<RouteStage>();
        while (true)
        {
            var mark = marks.GetValueOrDefault(stages.Count + 1);
            if (mark?.Skipped is { } skipped)
            {
                stages.Add(new RouteStage([.. skipped.Places.Select(static p => new RouteParticipant(p.UserId, p.Role, p.Address))], skipped.DaysLimit, mark.Conditions));
            }
            else if (present.TryDequeue(out var stage))
            {
                stages.Add(stage with { Conditions = mark?.Conditions });
            }
            else
            {
                return stages;
            }
        }
    }

    /// <summary>
    /// The conditions of the stages that are on a route, by the numbers they have there.
    /// </summary>
    /// <param name="conditional">The conditional stages.</param>
    /// <returns>The conditions by the number of the stage.</returns>
    internal static IReadOnlyDictionary<int, IReadOnlyList<StageCondition>> OnRoute(IReadOnlyList<ConditionalStage> conditional)
        => conditional
            .Where(static c => c.Skipped is null)
            .ToDictionary(c => c.Stage - conditional.Count(o => o.Skipped is not null && o.Stage < c.Stage), static c => c.Conditions);

    /// <summary>
    /// The operators a kind of field takes.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The operators; none for a text and a day, which no condition asks of.</returns>
    internal static IReadOnlyList<StageConditionOperator> OperatorsOf(DocumentFieldKind kind) => kind switch
    {
        DocumentFieldKind.Number =>
        [
            StageConditionOperator.GreaterThan,
            StageConditionOperator.GreaterOrEqual,
            StageConditionOperator.LessThan,
            StageConditionOperator.Equal,
            StageConditionOperator.NotEqual,
        ],
        DocumentFieldKind.Choice => [StageConditionOperator.Equal, StageConditionOperator.NotEqual, StageConditionOperator.In],
        DocumentFieldKind.Flag => [StageConditionOperator.IsTrue, StageConditionOperator.IsFalse],
        _ => [],
    };

    /// <summary>
    /// The stages somebody stands on.
    /// </summary>
    /// <param name="stages">The stages.</param>
    /// <returns>Those with participants.</returns>
    private static List<RouteStage> Standing(IReadOnlyList<RouteStage> stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        return stages.Where(static s => s.Participants.Count > 0).ToList();
    }

    /// <summary>
    /// Judges a document by one condition.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="stage">The number of the stage, for the message.</param>
    /// <param name="facts">What the document says.</param>
    /// <returns>Why the stage is skipped, or <see langword="null"/> when the condition is met.</returns>
    private static SkipReason? Judge(StageCondition condition, int stage, RouteFacts facts)
    {
        var (isMet, seen) = condition.Field switch
        {
            UnitField => (Compares(condition, value => Guid.TryParse(value, out var id) && facts.UnitPath.Contains(id)), facts.UnitName),
            TypeField => (Compares(condition, value => Guid.TryParse(value, out var id) && facts.TypeId == id), facts.TypeName),

            // The card of a contract is filled in after the document is saved: an amount nobody knows yet keeps the stage.
            AmountField => facts.Amount is { } amount ? (Compares(condition, amount), Format(amount)) : (true, string.Empty),
            _ => JudgeField(condition, stage, facts),
        };
        return isMet ? null : new SkipReason(condition, seen);
    }

    /// <summary>
    /// Judges a document by a condition on an own field of its type.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="stage">The number of the stage, for the messages.</param>
    /// <param name="facts">What the document says.</param>
    /// <returns>Whether it is met, and the value seen.</returns>
    private static (bool IsMet, string Seen) JudgeField(StageCondition condition, int stage, RouteFacts facts)
    {
        var definition = facts.Definitions.FirstOrDefault(d => d.Key == condition.Field && OperatorsOf(d.Kind).Contains(condition.Operator))
            ?? throw new DomainException(Texts.T("Умова етапу {0} стосується поля «{1}», якого немає в документа цього виду. Позначте етап «Завжди включати» або приберіть його.", stage, condition.Label));
        var value = facts.Fields.FirstOrDefault(f => f.Key == condition.Field)?.Value;
        if (condition.Operator is StageConditionOperator.IsTrue or StageConditionOperator.IsFalse)
        {
            // A flag nobody ticked is not set.
            var isSet = value == "true";
            return (isSet == (condition.Operator == StageConditionOperator.IsTrue), isSet ? "true" : "false");
        }

        if (string.IsNullOrEmpty(value))
        {
            throw new DomainException(Missing(definition.Label, stage));
        }

        if (definition.Kind != DocumentFieldKind.Number)
        {
            return (Compares(condition, option => option == value), value);
        }

        return decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? (Compares(condition, number), value)
            : throw new DomainException(Missing(definition.Label, stage));
    }

    /// <summary>
    /// What an author hears who left a field empty that a condition asks of.
    /// </summary>
    /// <param name="label">The field.</param>
    /// <param name="stage">The number of the stage.</param>
    /// <returns>The message.</returns>
    private static string Missing(string label, int stage) => Texts.T("Заповніть поле «{0}»: від нього залежить, чи буде в маршруті етап {1}.", label, stage);

    /// <summary>
    /// Compares by the values a document may have one of.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="isValue">Whether a value is the document's.</param>
    /// <returns>Whether the condition is met.</returns>
    private static bool Compares(StageCondition condition, Func<string, bool> isValue)
        => condition.Values.Any(isValue) == (condition.Operator != StageConditionOperator.NotEqual);

    /// <summary>
    /// Compares numbers.
    /// </summary>
    /// <param name="condition">The condition, whose value was checked as it was written.</param>
    /// <param name="number">The number of the document.</param>
    /// <returns>Whether the condition is met.</returns>
    private static bool Compares(StageCondition condition, decimal number)
    {
        var limit = decimal.Parse(condition.Values[0], NumberStyles.Float, CultureInfo.InvariantCulture);
        return condition.Operator switch
        {
            StageConditionOperator.GreaterThan => number > limit,
            StageConditionOperator.GreaterOrEqual => number >= limit,
            StageConditionOperator.LessThan => number < limit,
            StageConditionOperator.Equal => number == limit,
            StageConditionOperator.NotEqual => number != limit,
            _ => throw new InvalidOperationException("The operator compares no numbers."),
        };
    }

    /// <summary>
    /// Reads the number of a condition, written with a point or a comma.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="label">What the field is called.</param>
    /// <returns>The number with a point.</returns>
    private static string ReadNumber(string text, string label)
    {
        var written = text.Replace(',', '.');
        return written.Length <= NumberMaxLength
            && decimal.TryParse(written, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                ? Format(number)
                : throw new DomainException(Texts.T("Поле «{0}» в умові етапу порівнюється з числом.", label));
    }

    /// <summary>
    /// A number in its written form.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The number with a point, without zeros at its end.</returns>
    private static string Format(decimal number) => number.ToString("0.############################", CultureInfo.InvariantCulture);
}
