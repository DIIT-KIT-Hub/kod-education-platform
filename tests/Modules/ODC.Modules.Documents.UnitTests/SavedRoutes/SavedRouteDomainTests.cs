using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.SavedRoutes;

/// <summary>
/// The rules of a saved route itself: its people, its signature and whose it is.
/// </summary>
public sealed class SavedRouteDomainTests
{
    /// <summary>
    /// The people keep the order they were given in, on stages numbered without gaps, and nobody is named twice.
    /// </summary>
    [Fact]
    public void SignersKeepTheirOrder()
    {
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        var route = Route();

        route.SetStages([RouteOf.Stage((second, ParticipantRole.Approve)), RouteOf.Stage(), RouteOf.Stage((first, ParticipantRole.Sign))]);

        Assert.Equal([(second, ParticipantRole.Approve, 1, 1), (first, ParticipantRole.Sign, 2, 2)], route.Signers.Select(static s => (s.UserId, s.Role, s.Stage, s.Order)));
        Assert.Throws<DomainException>(() => route.SetStages(RouteOf.Sequence(second, first, second)));
    }

    /// <summary>
    /// A route names at least one person and no more than a document's.
    /// </summary>
    [Fact]
    public void SignersAreCounted()
    {
        var route = Route();

        Assert.Throws<DomainException>(() => route.SetStages([]));
        Assert.Throws<DomainException>(() => route.SetStages(RouteOf.Parallel(People(Document.MaxSigners + 1))));
        route.SetStages(RouteOf.Parallel(People(Document.MaxSigners)));
        Assert.Equal(Document.MaxSigners, route.Signers.Count);
    }

    /// <summary>
    /// The signature is left to the file, or complete: what is not named takes the default of the format.
    /// </summary>
    [Fact]
    public void SignatureIsWholeOrAbsent()
    {
        var route = Route();

        route.SetSignature(SignatureFormat.CAdES, null, null);
        Assert.Equal(
            (SignatureFormat.CAdES, SignatureChain.DefaultPackaging, SignatureChain.DefaultLevelOf(SignatureFormat.CAdES)),
            (route.SignatureFormat, route.SignaturePackaging, route.SignatureLevel));

        // Only CAdES has a choice of the packaging.
        route.SetSignature(SignatureFormat.PAdES, SignaturePackaging.Detached, null);
        Assert.Equal(SignatureChain.PackagingOf(SignatureFormat.PAdES, SignaturePackaging.Detached), route.SignaturePackaging);

        route.SetSignature(null, null, null);
        Assert.Equal((null, null, null), (route.SignatureFormat, route.SignaturePackaging, route.SignatureLevel));
    }

    /// <summary>
    /// Formats that collect no signatures in one file, levels of another format and a level without a format are refused.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="level">The level.</param>
    [Theory]
    [InlineData(SignatureFormat.XAdES, null)]
    [InlineData(SignatureFormat.AsicS, null)]
    [InlineData((SignatureFormat)99, null)]
    [InlineData(SignatureFormat.PAdES, "XL")]
    [InlineData(null, "B-LT")]
    public void SignatureFollowsTheRulesOfADocument(SignatureFormat? format, string? level)
        => Assert.Throws<DomainException>(() => Route().SetSignature(format, null, level));

    /// <summary>
    /// A route for recipients in the EU names its format, by the rules of a document; one left to the file is no longer such.
    /// </summary>
    [Fact]
    public void ARouteForTheEuNamesItsFormat()
    {
        var route = Route();

        Assert.Throws<DomainException>(() => route.SetSignature(null, null, null, international: true));
        Assert.Throws<DomainException>(() => route.SetSignature(SignatureFormat.CAdES, null, null, international: true));
        Assert.Throws<DomainException>(() => route.SetSignature(SignatureFormat.PAdES, null, "B-T", international: true));

        route.SetSignature(SignatureFormat.PAdES, null, null, international: true);
        Assert.Equal((SignatureFormat.PAdES, "B-LT", true), (route.SignatureFormat, route.SignatureLevel, route.SignatureInternational));

        route.SetSignature(null, null, null);
        Assert.False(route.SignatureInternational);
    }

    /// <summary>
    /// Sharing keeps who shared the route; taking it back gives it to whoever did that.
    /// </summary>
    [Fact]
    public void ATakenBackRouteBelongsToWhoTookIt()
    {
        var (owner, other) = (Guid.NewGuid(), Guid.NewGuid());
        var route = new SavedRoute(owner, " Відпустка ", isShared: false);
        Assert.Equal("Відпустка", route.Name);

        route.Share(isShared: true, other);
        Assert.Equal((true, owner), (route.IsShared, route.OwnerId));

        route.Share(isShared: false, other);
        Assert.Equal((false, other), (route.IsShared, route.OwnerId));
    }

    /// <summary>
    /// A saved route asks somebody for something and holds neither the data of people without accounts nor, when it is personal,
    /// conditions; one that asks about a field names the type the field is of.
    /// </summary>
    [Fact]
    public void WhatBelongsToOneDocumentIsNotSaved()
    {
        var signer = RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Sign));
        var guest = new RouteParticipant(Guid.Empty, ParticipantRole.Sign, Invitee: new Invitee("Олена Бондар", "olena@example.com", "1234567899", null));
        var byUnit = signer with { Conditions = [new StageCondition(StageConditions.UnitField, StageConditionOperator.In, [Guid.NewGuid().ToString()], string.Empty, [])] };
        var byField = signer with { Conditions = [new StageCondition("urgent", StageConditionOperator.IsTrue, [], string.Empty, [])] };
        var route = Route();

        Assert.Throws<DomainException>(() => route.SetStages([RouteOf.Stage((Guid.NewGuid(), ParticipantRole.Inform))]));
        Assert.Throws<DomainException>(() => route.SetStages([new RouteStage([guest])]));
        Assert.Equal(SavedRoute.OnlySharedMessage(), Assert.Throws<DomainException>(() => route.SetStages([byUnit])).Message);
        route.WriteFor(Guid.NewGuid());
        Assert.Null(route.ForTypeId);

        route.Share(isShared: true, Guid.NewGuid());
        route.SetStages([byUnit]);
        Assert.Equal(SavedRoute.NeedsTypeMessage(), Assert.Throws<DomainException>(() => route.SetStages([byField])).Message);
        route.WriteFor(Guid.NewGuid());
        route.SetStages([byField]);

        // The same route again keeps its rows.
        var kept = Assert.Single(route.Signers);
        route.SetStages([byField]);
        Assert.Same(kept, Assert.Single(route.Signers));
        Assert.Single(route.ConditionalStages);
    }

    /// <summary>
    /// A personal route.
    /// </summary>
    /// <returns>The route.</returns>
    private static SavedRoute Route() => new(Guid.NewGuid(), "Маршрут", isShared: false);

    /// <summary>
    /// Makes up people.
    /// </summary>
    /// <param name="count">How many.</param>
    /// <returns>Their identifiers.</returns>
    private static Guid[] People(int count) => [.. Enumerable.Range(0, count).Select(static _ => Guid.NewGuid())];
}
