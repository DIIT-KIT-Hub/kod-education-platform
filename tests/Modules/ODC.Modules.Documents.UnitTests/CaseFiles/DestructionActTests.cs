using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The rules of an act of destruction by itself: three different people, its number typed, its term.
/// </summary>
public sealed class DestructionActTests
{
    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2028, 1, 10, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The people of the tests.
    /// </summary>
    private static readonly Guid[] People = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];

    /// <summary>
    /// Every way three roles are shared among three people, with whether an act may be approved so.
    /// </summary>
    /// <returns>The combinations: who prepares, who approves as the expert, who as the head.</returns>
    public static TheoryData<int, int, int> Combinations()
    {
        var data = new TheoryData<int, int, int>();
        for (var combination = 0; combination < 27; combination++)
        {
            data.Add(combination / 9, (combination / 3) % 3, combination % 3);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Combinations))]
    public void Only_three_different_people_make_an_approved_act(int preparer, int expert, int head)
    {
        var isAllowed = preparer != expert && preparer != head && expert != head;
        foreach (var expertFirst in new[] { true, false })
        {
            var act = new DestructionAct(2028, 1, null, People[preparer], Now);
            var refused = false;
            foreach (var approver in expertFirst ? [DestructionApprover.Expert, DestructionApprover.Head] : new[] { DestructionApprover.Head, DestructionApprover.Expert })
            {
                refused |= Record.Exception(() => act.Approve(approver, People[approver == DestructionApprover.Expert ? expert : head], Now)) is DomainException;
            }

            Assert.Equal(!isAllowed, refused);
            Assert.Equal(isAllowed ? DestructionActState.Approved : DestructionActState.Pending, act.State);
        }
    }

    [Fact]
    public void An_act_without_both_approvals_is_not_carried_out()
    {
        var act = new DestructionAct(2028, 1, null, People[0], Now);
        Assert.Throws<DomainException>(() => act.BeginExecution(People[0], "2028/1", Now));

        act.Approve(DestructionApprover.Expert, People[1], Now);
        Assert.Throws<DomainException>(() => act.BeginExecution(People[0], "2028/1", Now));
        Assert.Equal(DestructionActState.Pending, act.State);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2028/10")]
    [InlineData("так")]
    public void The_number_is_typed_exactly(string typed)
        => Assert.Throws<DomainException>(() => Approved().BeginExecution(People[0], typed, Now));

    [Fact]
    public void Only_the_preparer_or_the_head_carries_it_out_within_its_term()
    {
        Assert.Throws<DomainException>(() => Approved().BeginExecution(People[1], "2028/1", Now));
        Assert.Throws<DomainException>(() => Approved().BeginExecution(Guid.NewGuid(), "2028/1", Now));
        Assert.Throws<DomainException>(() => Approved().BeginExecution(People[0], "2028/1", Now.AddDays(DestructionAct.ExecutionDays).AddSeconds(1)));

        foreach (var person in new[] { People[0], People[2] })
        {
            var act = Approved();
            act.BeginExecution(person, " 2028/1 ", Now.AddDays(DestructionAct.ExecutionDays));
            Assert.Equal(DestructionActState.Executing, act.State);
            Assert.Throws<DomainException>(() => act.Cancel(person, Now));
        }
    }

    [Fact]
    public void Only_somebody_not_involved_refuses()
    {
        var act = new DestructionAct(2028, 1, null, People[0], Now);
        Assert.Throws<DomainException>(() => act.Refuse(People[0], "Ще потрібні", Now));

        act.Refuse(People[1], "Ще потрібні", Now);
        Assert.Equal(DestructionActState.Refused, act.State);
        Assert.Throws<DomainException>(() => act.Approve(DestructionApprover.Head, People[2], Now));
    }

    /// <summary>
    /// An act with both approvals.
    /// </summary>
    /// <returns>The act.</returns>
    private static DestructionAct Approved()
    {
        var act = new DestructionAct(2028, 1, null, People[0], Now);
        act.Approve(DestructionApprover.Expert, People[1], Now);
        act.Approve(DestructionApprover.Head, People[2], Now);
        return act;
    }
}
