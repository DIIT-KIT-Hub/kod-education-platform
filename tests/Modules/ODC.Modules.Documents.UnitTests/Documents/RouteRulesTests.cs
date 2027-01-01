using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The rules of a route by themselves: who may stand on it, in which role, how many of them, and when two places of it are the same.
/// </summary>
public sealed class RouteRulesTests
{
    /// <summary>
    /// A position whose holders are asked.
    /// </summary>
    private static readonly RouteAddress Position = new(RouteSourceKind.Position, Guid.NewGuid(), Guid.NewGuid(), "Юрист");

    /// <summary>
    /// A group one of whose people is asked.
    /// </summary>
    private static readonly RouteAddress Group = new(RouteSourceKind.Group, Guid.NewGuid(), null, "Кошторисна комісія");

    /// <summary>
    /// A person without an account.
    /// </summary>
    private static readonly Invitee Guest = new("Олена Бондар", "olena@example.com", "1234567899", null);

    [Fact]
    public void Empty_stages_are_left_out_and_the_rest_are_numbered_anew()
    {
        var steps = RouteRules.Lay([new RouteStage([]), Of(Person(ParticipantRole.Approve)) with { DaysLimit = 3 }, new RouteStage([]), Of(Person(ParticipantRole.Sign), To(Group))]);

        Assert.Equal([(1, 1, 3), (2, 2, null), (2, 3, (int?)null)], steps.Select(static s => (s.Stage, s.Order, s.DaysLimit)));
        Assert.Equal((Guid.Empty, Group), (steps[2].UserId, steps[2].Address));
    }

    [Fact]
    public void A_place_that_is_no_person_names_a_whole_position_or_group()
    {
        RouteAddress[] broken =
        [
            Position with { RoleId = null },
            Position with { SourceId = Guid.Empty },
            Group with { RoleId = Guid.NewGuid() },
            Group with { Kind = RouteSourceKind.Person },
        ];

        Assert.All(broken, static address => Refuses("Оберіть посаду або групу", Of(To(address))));
        Assert.Equal(2, RouteRules.Lay([Of(To(Position), To(Group))]).Count);
    }

    [Fact]
    public void A_route_has_people_days_and_roles_within_their_limits()
    {
        Refuses("більше 50", Of([.. Enumerable.Range(0, Document.MaxSigners + 1).Select(static _ => Person(ParticipantRole.Sign))]));
        Refuses("Оберіть роль", Of(Person((ParticipantRole)99)));
        Refuses("Строк етапу", Of(Person(ParticipantRole.Sign)) with { DaysLimit = 0 });
        Refuses("Строк етапу", Of(Person(ParticipantRole.Sign)) with { DaysLimit = 366 });
        Refuses("лише один раз", Of(To(Group)), Of(To(Group with { Name = "Та сама група" })));
    }

    [Fact]
    public void A_person_without_an_account_only_signs_and_stands_once()
    {
        Refuses("може лише підписати", Of(Invited(Guest) with { Role = ParticipantRole.Approve }));
        Refuses("може лише підписати", Of(Invited(Guest) with { Address = Group }));
        Refuses("зовнішнього підписанта", Of(Invited(Guest), Invited(Guest with { TaxNumber = null, Edrpou = "14360570" })));
        Refuses("зовнішнього підписанта", Of(Invited(Guest), Invited(Guest with { Email = "other@example.com" })));
        Refuses("не більше 10", Of([.. Enumerable.Range(0, Invitee.MaxPerDocument + 1).Select(static n => Invited(Guest with { Email = $"p{n}@example.com", TaxNumber = $"{n}" }))]));

        Assert.Equal(2, RouteRules.Lay([Of(Invited(Guest), Invited(Guest with { Email = "other@example.com", Edrpou = "14360570" }))]).Count);
    }

    [Fact]
    public void A_seal_is_put_by_a_named_person_once_a_stage_and_three_times_a_route()
    {
        Refuses("названа людина", Of(To(Position) with { Role = ParticipantRole.Seal }));
        Refuses("лише один учасник", Of(Person(ParticipantRole.Seal), Person(ParticipantRole.Seal)));
        Refuses("щонайбільше 3", [.. Enumerable.Range(0, RouteRules.MaxSeals + 1).Select(static _ => Of(Person(ParticipantRole.Seal)))]);

        Assert.Equal(3, RouteRules.Lay([.. Enumerable.Range(0, RouteRules.MaxSeals).Select(static _ => Of(Person(ParticipantRole.Seal)))]).Count);
    }

    [Fact]
    public void An_address_is_the_same_whatever_it_is_called()
    {
        var renamed = Position with { Name = "Юрисконсульт" };
        Assert.Equal(Position, renamed);
        Assert.Equal(Position.GetHashCode(), renamed.GetHashCode());

        Assert.All(
            new[] { Position with { Kind = RouteSourceKind.Group }, Position with { SourceId = Guid.NewGuid() }, Position with { RoleId = null }, null },
            static other => Assert.False(Position.Equals(other)));
    }

    [Fact]
    public void A_condition_matches_by_what_it_compares_and_equals_with_its_names()
    {
        var condition = new StageCondition("kind", StageConditionOperator.In, ["a", "b"], "Вид", ["Товари", "Послуги"]);
        Assert.True(condition.Matches(condition with { Label = "Інша назва", Names = [] }));
        Assert.Equal(condition, condition with { Values = ["a", "b"], Names = ["Товари", "Послуги"] });
        Assert.Equal(condition.GetHashCode(), (condition with { Values = ["a", "b"] }).GetHashCode());

        StageCondition?[] others =
        [
            condition with { Field = "sum" },
            condition with { Operator = StageConditionOperator.Equal },
            condition with { Values = ["b", "a"] },
            condition with { Label = "Інша назва" },
            condition with { Names = ["Товари"] },
            null,
        ];
        Assert.All(others, other => Assert.False(condition.Equals(other)));

        Assert.Equal("Вид In Товари | Послуги", condition.ToString());
        Assert.Equal("urgent IsTrue", new StageCondition("urgent", StageConditionOperator.IsTrue, [], string.Empty, []).ToString());
        Assert.Equal("sum GreaterThan 5", new StageCondition("sum", StageConditionOperator.GreaterThan, ["5"], string.Empty, []).ToString());
    }

    [Fact]
    public void A_field_of_a_type_equals_another_with_the_same_rules_and_reads_as_they_are()
    {
        var field = new DocumentFieldDefinition("kind", "Вид", DocumentFieldKind.Choice, true, null, ["Товари", "Послуги"]);
        Assert.Equal(field, field with { Options = ["Товари", "Послуги"] });
        Assert.Equal(field.GetHashCode(), (field with { Options = ["Товари", "Послуги"] }).GetHashCode());

        DocumentFieldDefinition?[] others =
        [
            field with { Key = "other" },
            field with { Label = "Інше" },
            field with { Kind = DocumentFieldKind.Text },
            field with { IsRequired = false },
            field with { MaxLength = 5 },
            field with { Meaning = DocumentFieldMeaning.Number },
            field with { Options = ["Товари"] },
            null,
        ];
        Assert.All(others, other => Assert.False(field.Equals(other)));

        Assert.Equal("kind «Вид» (Choice, required: Товари | Послуги)", field.ToString());
        Assert.Equal(
            "number «Номер» (Text, max 20, means Number)",
            new DocumentFieldDefinition("number", "Номер", DocumentFieldKind.Text, false, 20, [], DocumentFieldMeaning.Number).ToString());
    }

    /// <summary>
    /// A stage.
    /// </summary>
    /// <param name="people">Who stands on it.</param>
    /// <returns>The stage.</returns>
    private static RouteStage Of(params RouteParticipant[] people) => new(people);

    /// <summary>
    /// A person of the cabinet.
    /// </summary>
    /// <param name="role">What they do.</param>
    /// <returns>The place.</returns>
    private static RouteParticipant Person(ParticipantRole role) => new(Guid.NewGuid(), role);

    /// <summary>
    /// A position or a group that approves.
    /// </summary>
    /// <param name="address">Which one.</param>
    /// <returns>The place.</returns>
    private static RouteParticipant To(RouteAddress address) => new(Guid.Empty, ParticipantRole.Approve, address);

    /// <summary>
    /// A person without an account who signs.
    /// </summary>
    /// <param name="invitee">Who.</param>
    /// <returns>The place.</returns>
    private static RouteParticipant Invited(Invitee invitee) => new(Guid.Empty, ParticipantRole.Sign, Invitee: invitee);

    /// <summary>
    /// Asserts that a route is refused.
    /// </summary>
    /// <param name="words">What the refusal says.</param>
    /// <param name="stages">The route.</param>
    private static void Refuses(string words, params RouteStage[] stages)
        => Assert.Contains(words, Assert.Throws<DomainException>(() => RouteRules.Lay(stages)).Message, StringComparison.Ordinal);
}
