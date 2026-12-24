using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The stages of a route and what each role is asked for.
/// </summary>
public sealed class DocumentRouteTests
{
    private const ParticipantRole Sign = ParticipantRole.Sign;
    private const ParticipantRole Approve = ParticipantRole.Approve;
    private const ParticipantRole Acknowledge = ParticipantRole.Acknowledge;
    private const ParticipantRole Inform = ParticipantRole.Inform;
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Author = Guid.CreateVersion7();
    private static readonly Guid First = Guid.CreateVersion7();
    private static readonly Guid Second = Guid.CreateVersion7();
    private static readonly Guid Third = Guid.CreateVersion7();
    private static readonly Guid Fourth = Guid.CreateVersion7();

    [Fact]
    public void The_next_stage_opens_when_everyone_asked_on_the_current_one_acted()
    {
        var document = Sent(RouteOf.Stage((First, Approve), (Second, Acknowledge)), RouteOf.Stage((Third, Sign)));

        Assert.Equal(1, document.CurrentStage);
        Assert.True(document.IsAwaiting(First, Approve));
        Assert.True(document.IsAwaiting(Second, Acknowledge));
        Assert.False(document.IsAwaitingSignatureFrom(Third));

        document.Approve(First, " Згода ", Now);
        Assert.Equal(1, document.CurrentStage);
        document.Acknowledge(Second, Now);

        Assert.Equal(2, document.CurrentStage);
        Assert.True(document.IsAwaitingSignatureFrom(Third));
        Assert.Equal((SignerStatus.Approved, "Згода", Now), Of(document, First));
        Assert.Equal((SignerStatus.Acknowledged, null, Now), Of(document, Second));

        Signature(document, Third);
        Assert.Equal((DocumentStatus.Signed, null, Now), (document.Status, document.CurrentStage, document.CompletedAt));
    }

    [Fact]
    public void Everyone_does_only_what_their_role_asks_and_only_once_on_their_stage()
    {
        var document = Sent(RouteOf.Stage((First, Approve), (Second, Sign)), RouteOf.Stage((Third, Approve), (Fourth, Inform)));

        Assert.Throws<DomainException>(() => Signature(document, First));
        Assert.Throws<DomainException>(() => document.BeginSigning(First, Now));
        Assert.Throws<DomainException>(() => document.Reject(First, "Ні", Now));
        Assert.Throws<DomainException>(() => document.Approve(Second, null, Now));
        Assert.Throws<DomainException>(() => document.Acknowledge(First, Now));
        Assert.Throws<DomainException>(() => document.Approve(Third, null, Now));
        Assert.Throws<DomainException>(() => document.Acknowledge(Fourth, Now));
        Assert.Throws<DomainException>(() => document.Approve(Author, null, Now));

        document.Approve(First, null, Now);
        Assert.Throws<DomainException>(() => document.Approve(First, null, Now));
        Assert.Throws<DomainException>(() => document.DeclineApproval(First, "Передумав", Now));
    }

    [Fact]
    public void A_route_without_signers_ends_approved_and_is_archived_not_deleted()
    {
        var document = Sent(RouteOf.Stage((First, Approve)), RouteOf.Stage((Second, Acknowledge)));
        document.Approve(First, null, Now);
        document.Acknowledge(Second, Now.AddMinutes(1));

        Assert.Equal((DocumentStatus.Approved, Now.AddMinutes(1)), (document.Status, document.CompletedAt!.Value));
        Assert.True(document.IsSent);
        Assert.False(document.CanBeDeleted);
        Assert.Throws<DomainException>(document.EnsureCanBeDeleted);

        document.Archive();
        Assert.Equal((DocumentStatus.Archived, DocumentStatus.Approved), (document.Status, document.ArchivedFrom!.Value));
        document.Restore();
        Assert.Equal(DocumentStatus.Approved, document.Status);
    }

    [Fact]
    public void The_informed_are_told_when_their_stage_opens_and_never_block()
    {
        var document = Sent(RouteOf.Stage((First, Inform)), RouteOf.Stage((Second, Approve)), RouteOf.Stage((Third, Inform)));

        Assert.Equal(2, document.CurrentStage);
        Assert.Equal(SignerStatus.Informed, Of(document, First).Status);
        Assert.Equal(SignerStatus.Pending, Of(document, Third).Status);

        document.Approve(Second, null, Now);

        Assert.Equal(DocumentStatus.Approved, document.Status);
        Assert.Equal(SignerStatus.Informed, Of(document, Third).Status);
    }

    [Fact]
    public void An_approver_who_declines_refuses_the_document_with_a_reason()
    {
        var document = Sent(RouteOf.Stage((First, Approve), (Second, Approve)), RouteOf.Stage((Third, Sign), (Fourth, Inform)));

        Assert.Throws<DomainException>(() => document.DeclineApproval(First, " ", Now));
        document.DeclineApproval(First, "Немає бюджету", Now);

        Assert.Equal(DocumentStatus.Rejected, document.Status);
        Assert.Equal((SignerStatus.Rejected, "Немає бюджету", Now), Of(document, First));
        Assert.Throws<DomainException>(() => document.Approve(Second, null, Now));
        Assert.Equal(SignerStatus.Pending, Of(document, Fourth).Status);
    }

    [Fact]
    public void Sending_again_asks_for_every_approval_again_and_keeps_the_signatures_of_the_same_file()
    {
        var document = Sent(RouteOf.Stage((First, Approve)), RouteOf.Stage((Second, Sign)), RouteOf.Stage((Third, Approve)));
        document.Approve(First, "Згода", Now);
        Signature(document, Second);
        document.DeclineApproval(Third, "Уточніть", Now);

        document.Submit(Now.AddHours(1));

        Assert.Equal((DocumentStatus.InSigning, 1), (document.Status, document.CurrentStage!.Value));
        Assert.Equal((SignerStatus.Pending, null, null), Of(document, First));
        Assert.Equal(SignerStatus.Signed, Of(document, Second).Status);
        Assert.Equal("Уточніть", Assert.Single(document.Refusals).Reason);

        document.Approve(First, null, Now.AddHours(1));
        Assert.Equal(3, document.CurrentStage);
        document.Approve(Third, null, Now.AddHours(1));
        Assert.Equal(DocumentStatus.Signed, document.Status);
    }

    [Fact]
    public void Withdrawing_forgets_the_decisions()
    {
        var document = Sent(RouteOf.Stage((First, Approve), (Fourth, Inform)), RouteOf.Stage((Second, Sign)));
        document.Approve(First, "Згода", Now);

        document.Withdraw(Author, Now);

        Assert.Equal(DocumentStatus.Draft, document.Status);
        Assert.All(document.Signers, static s => Assert.Equal((SignerStatus.Pending, null, null), (s.Status, s.Comment, s.DecidedAt)));
    }

    [Fact]
    public void A_signature_goes_with_the_role_of_its_signer_and_an_approval_simply_goes()
    {
        var document = Sent(RouteOf.Stage((First, Sign), (Second, Approve)), RouteOf.Stage((Third, Approve)));
        Signature(document, First);
        document.Approve(Second, null, Now);
        document.DeclineApproval(Third, "Змініть маршрут", Now);

        Assert.Empty(document.SetRoute([RouteOf.Stage((First, Sign)), RouteOf.Stage((Third, Approve))], Now));
        Assert.Single(document.SetRoute([RouteOf.Stage((First, Approve)), RouteOf.Stage((Third, Approve))], Now));
        Assert.Empty(document.Signatures);
    }

    [Fact]
    public void A_changed_role_or_stage_keeps_the_admission_of_who_stays()
    {
        var document = Draft([RouteOf.Stage((First, Sign), (Second, Sign))]);

        document.SetRoute([RouteOf.Stage((Second, Approve)), RouteOf.Stage((First, Sign), (Third, Inform))], Now.AddHours(1));

        Assert.Equal(
            [(Second, Approve, 1, 1, Now), (First, Sign, 2, 2, Now), (Third, Inform, 2, 3, Now.AddHours(1))],
            document.Signers.OrderBy(static s => s.Order).Select(static s => (s.UserId, s.Role, s.Stage, s.Order, s.AdmittedAt)));
    }

    [Fact]
    public void A_route_needs_somebody_to_act_and_names_nobody_twice()
    {
        Assert.Throws<DomainException>(() => Draft([]).Submit(Now));
        Assert.Throws<DomainException>(() => Draft([RouteOf.Stage((First, Inform))]).Submit(Now));
        Assert.Throws<DomainException>(() => Draft([RouteOf.Stage((First, Sign)), RouteOf.Stage((First, Approve))]));
        Assert.Throws<DomainException>(() => Draft([RouteOf.Stage((First, (ParticipantRole)99))]));
        Assert.Throws<DomainException>(() => Draft(RouteOf.Parallel([.. Enumerable.Range(0, Document.MaxSigners + 1).Select(static _ => Guid.NewGuid())])));
    }

    private static (SignerStatus Status, string? Comment, DateTimeOffset? DecidedAt) Of(Document document, Guid person)
    {
        var step = document.Signers.Single(s => s.UserId == person);
        return (step.Status, step.Comment, step.DecidedAt);
    }

    private static Document Draft(IReadOnlyList<RouteStage> stages)
    {
        var document = new Document("2026/000001", "Про затвердження графіка", null, BuiltInDocumentTypes.Order, Author, Guid.CreateVersion7(), DocumentFile());
        document.SetRoute(stages, Now);
        return document;
    }

    private static Document Sent(params RouteStage[] stages)
    {
        var document = Draft(stages);
        document.Submit(Now);
        return document;
    }

    private static void Signature(Document document, Guid signer)
        => document.AddSignature(
            signer,
            SignatureFormat.CAdES,
            document.SignaturePackaging,
            document.SignatureLevel,
            KeyMediaType.File,
            new StoredFile("order.p7s", "application/pkcs7-signature", 2048, new string('b', 64), "signatures/2026/10/" + new string('1', 32)),
            new SignerCertificate("Коваленко Марія Андріївна", null, "1234567899", "КНЕДП", "5E984D526F82F38F", null, null),
            Now,
            Now,
            document.LatestSignature?.Id,
            SignatureCheck.Server,
            DocumentFile().Sha256);

    private static StoredFile DocumentFile() => new("order.pdf", "application/pdf", 1024, new string('a', 64), "documents/2026/10/" + new string('0', 32));
}
