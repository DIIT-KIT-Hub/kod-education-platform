using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The rules of conditional stages by themselves: what a condition may say, how it is judged, and how the skipped stages leave the route
/// and come back.
/// </summary>
public sealed class StageConditionsTests
{
    /// <summary>
    /// The unit of the document.
    /// </summary>
    private static readonly Guid Unit = new("11111111-1111-1111-1111-111111111111");

    /// <summary>
    /// The unit above it.
    /// </summary>
    private static readonly Guid Above = new("22222222-2222-2222-2222-222222222222");

    /// <summary>
    /// The type of the document.
    /// </summary>
    private static readonly Guid Type = new("33333333-3333-3333-3333-333333333333");

    /// <summary>
    /// What the document of the tests says.
    /// </summary>
    private static readonly RouteFacts Facts = new(
        Type,
        "Рахунок",
        [
            new DocumentFieldDefinition("sum", "Сума", DocumentFieldKind.Number, false, null, []),
            new DocumentFieldDefinition("kind", "Вид закупівлі", DocumentFieldKind.Choice, false, null, ["Товари", "Послуги"]),
            new DocumentFieldDefinition("urgent", "Терміново", DocumentFieldKind.Flag, false, null, []),
            new DocumentFieldDefinition("empty", "Порожнє", DocumentFieldKind.Number, false, null, []),
        ],
        [
            new DocumentFieldValue("sum", "Сума", DocumentFieldKind.Number, "80000"),
            new DocumentFieldValue("kind", "Вид закупівлі", DocumentFieldKind.Choice, "Товари"),
        ],
        [Above, Unit],
        "Відділ кадрів",
        1000.5m);

    [Theory]
    [InlineData("sum", StageConditionOperator.GreaterThan, "80000", false)]
    [InlineData("sum", StageConditionOperator.GreaterThan, "79999.99", true)]
    [InlineData("sum", StageConditionOperator.GreaterOrEqual, "80000", true)]
    [InlineData("sum", StageConditionOperator.GreaterOrEqual, "80000.01", false)]
    [InlineData("sum", StageConditionOperator.LessThan, "80000", false)]
    [InlineData("sum", StageConditionOperator.LessThan, "80001", true)]
    [InlineData("sum", StageConditionOperator.Equal, "80000.00", true)]
    [InlineData("sum", StageConditionOperator.NotEqual, "80000", false)]
    [InlineData("kind", StageConditionOperator.Equal, "Товари", true)]
    [InlineData("kind", StageConditionOperator.Equal, "Послуги", false)]
    [InlineData("kind", StageConditionOperator.NotEqual, "Послуги", true)]
    [InlineData("kind", StageConditionOperator.In, "Послуги|Товари", true)]
    [InlineData("kind", StageConditionOperator.In, "Послуги", false)]
    [InlineData("urgent", StageConditionOperator.IsTrue, "", false)]
    [InlineData("urgent", StageConditionOperator.IsFalse, "", true)]
    [InlineData("$unit", StageConditionOperator.Equal, "11111111-1111-1111-1111-111111111111", true)]
    [InlineData("$unit", StageConditionOperator.Equal, "22222222-2222-2222-2222-222222222222", true)]
    [InlineData("$unit", StageConditionOperator.NotEqual, "22222222-2222-2222-2222-222222222222", false)]
    [InlineData("$unit", StageConditionOperator.In, "33333333-3333-3333-3333-333333333333", false)]
    [InlineData("$type", StageConditionOperator.Equal, "33333333-3333-3333-3333-333333333333", true)]
    [InlineData("$type", StageConditionOperator.NotEqual, "33333333-3333-3333-3333-333333333333", false)]
    [InlineData("$amount", StageConditionOperator.GreaterThan, "1000", true)]
    [InlineData("$amount", StageConditionOperator.LessThan, "1000.5", false)]
    public void A_stage_is_on_the_route_only_when_its_condition_is_met(string field, StageConditionOperator comparison, string values, bool isMet)
        => Assert.Equal(isMet ? 2 : 1, StageConditions.Decide(Route(When(field, comparison, values)), Facts).Included.Count);

    [Fact]
    public void An_amount_nobody_knows_yet_keeps_the_stage()
        => Assert.Equal(2, StageConditions.Decide(Route(When("$amount", StageConditionOperator.GreaterThan, "1000000")), Facts with { Amount = null }).Included.Count);

    [Fact]
    public void Every_condition_of_a_stage_must_be_met_and_the_failed_ones_are_kept_with_what_was_seen()
    {
        var met = When("kind", StageConditionOperator.Equal, "Товари");
        var failed = When("sum", StageConditionOperator.GreaterThan, "100000");

        var decision = StageConditions.Decide(Route(met, failed), Facts);

        var skipped = Assert.Single(decision.Conditional).Skipped;
        Assert.NotNull(skipped);
        Assert.Equal([new SkipReason(failed, "80000")], skipped.Reasons);
    }

    [Fact]
    public void An_empty_field_and_a_field_the_type_lacks_are_named_instead_of_being_guessed()
    {
        var empty = Assert.Throws<DomainException>(static () => StageConditions.Decide(Route(When("empty", StageConditionOperator.GreaterThan, "1")), Facts));
        Assert.Contains("«Порожнє»", empty.Message, StringComparison.Ordinal);

        var missing = Assert.Throws<DomainException>(static () => StageConditions.Decide(Route(When("gone", StageConditionOperator.IsTrue, string.Empty) with { Label = "Зникле" }), Facts));
        Assert.Contains("«Зникле»", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_route_nobody_acts_on_is_refused()
    {
        RouteStage[] route =
        [
            RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Approve)) with { Conditions = [When("sum", StageConditionOperator.GreaterThan, "100000")] },
            RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Inform)),
        ];

        Assert.Throws<DomainException>(() => StageConditions.Decide(route, Facts));
    }

    [Fact]
    public void The_skipped_stages_come_back_in_their_places()
    {
        var condition = When("sum", StageConditionOperator.GreaterThan, "100000");
        RouteStage[] route =
        [
            RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Approve)) with { DaysLimit = 3, Conditions = [condition] },
            RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Sign)),
            RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Approve), (Guid.NewGuid(), ParticipantRole.Inform)) with { Conditions = [condition] },
            RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Acknowledge)) with { Conditions = [When("urgent", StageConditionOperator.IsFalse, string.Empty)] },
        ];

        var decision = StageConditions.Decide(route, Facts);
        var whole = StageConditions.Unfold(RouteRules.Lay(decision.Included), decision.Conditional);

        Assert.Equal(2, decision.Included.Count);
        Assert.Equal(route.Length, whole.Count);
        Assert.All(route.Zip(whole), static pair =>
        {
            Assert.Equal(pair.First.Participants, pair.Second.Participants);
            Assert.Equal(pair.First.DaysLimit, pair.Second.DaysLimit);
            Assert.Equal(pair.First.Conditions ?? [], pair.Second.Conditions ?? []);
        });

        // The third stage of the sent route does not exist; its second one is the fourth of the whole route.
        Assert.Equal([2], StageConditions.OnRoute(decision.Conditional).Keys);
    }

    [Fact]
    public void A_stage_has_at_most_three_conditions_and_no_external_signer()
    {
        var condition = When("urgent", StageConditionOperator.IsTrue, string.Empty);
        Assert.Throws<DomainException>(() => StageConditions.Of(Route(condition, condition, condition, condition)));
        Assert.Single(StageConditions.Of(Route(condition, condition, condition)));

        var invited = new RouteStage([new RouteParticipant(Guid.Empty, ParticipantRole.Sign, Invitee: Invitee.Read("Марія Партнер", "partner@example.com", null, "12345678"))], null, [condition]);
        Assert.Throws<DomainException>(() => StageConditions.Of([invited]));
    }

    [Theory]
    [InlineData(DocumentFieldKind.Number, StageConditionOperator.In, "1")]
    [InlineData(DocumentFieldKind.Number, StageConditionOperator.GreaterThan, "")]
    [InlineData(DocumentFieldKind.Number, StageConditionOperator.GreaterThan, "сто")]
    [InlineData(DocumentFieldKind.Number, StageConditionOperator.GreaterThan, "1|2")]
    [InlineData(DocumentFieldKind.Choice, StageConditionOperator.GreaterThan, "Товари")]
    [InlineData(DocumentFieldKind.Choice, StageConditionOperator.In, "")]
    [InlineData(DocumentFieldKind.Flag, StageConditionOperator.Equal, "true")]
    [InlineData(DocumentFieldKind.Flag, StageConditionOperator.IsTrue, "true")]
    [InlineData(DocumentFieldKind.Text, StageConditionOperator.Equal, "текст")]
    [InlineData(DocumentFieldKind.Date, StageConditionOperator.GreaterThan, "2026-01-01")]
    public void A_condition_that_does_not_suit_its_field_is_refused(DocumentFieldKind kind, StageConditionOperator comparison, string values)
        => Assert.Throws<DomainException>(() => StageConditions.Read(When("field", comparison, values), kind, "Поле"));

    [Fact]
    public void A_number_is_kept_in_one_form()
        => Assert.Equal(["100000.5"], StageConditions.Read(When("sum", StageConditionOperator.GreaterThan, " 100000,50 "), DocumentFieldKind.Number, "Сума").Values);

    /// <summary>
    /// A condition.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <param name="comparison">The operator.</param>
    /// <param name="values">The values, a bar between them.</param>
    /// <returns>The condition.</returns>
    private static StageCondition When(string field, StageConditionOperator comparison, string values)
        => new(field, comparison, values.Split('|', StringSplitOptions.RemoveEmptyEntries), string.Empty, []);

    /// <summary>
    /// A route whose first stage has conditions and whose second one has none.
    /// </summary>
    /// <param name="conditions">The conditions.</param>
    /// <returns>The route.</returns>
    private static RouteStage[] Route(params StageCondition[] conditions)
        => [RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Approve)) with { Conditions = conditions }, RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Sign))];
}
