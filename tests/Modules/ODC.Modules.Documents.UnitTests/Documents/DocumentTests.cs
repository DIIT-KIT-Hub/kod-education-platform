using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Documents;

public sealed class DocumentTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Author = Guid.CreateVersion7();
    private static readonly Guid First = Guid.CreateVersion7();
    private static readonly Guid Second = Guid.CreateVersion7();
    private static readonly Guid Third = Guid.CreateVersion7();

    [Fact]
    public void Sequential_route_only_allows_the_current_signer()
    {
        var document = CreateDocument(RouteOf.Sequence(First, Second));
        document.Submit(Now);

        Assert.True(document.IsAwaitingSignatureFrom(First));
        Assert.False(document.IsAwaitingSignatureFrom(Second));
        Assert.Throws<DomainException>(() => Sign(document, Second));

        Sign(document, First);
        Assert.True(document.IsAwaitingSignatureFrom(Second));
    }

    [Fact]
    public void Parallel_route_allows_any_pending_signer()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);

        Assert.True(document.IsAwaitingSignatureFrom(First));
        Assert.True(document.IsAwaitingSignatureFrom(Second));
    }

    [Fact]
    public void Document_becomes_signed_when_every_signer_signed()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);

        Sign(document, Second);
        Assert.Equal(DocumentStatus.InSigning, document.Status);

        Sign(document, First);
        Assert.Equal(DocumentStatus.Signed, document.Status);
        Assert.Equal(2, document.Signatures.Count);
        Assert.NotNull(document.CompletedAt);
    }

    [Fact]
    public void Rejection_stops_the_route_and_requires_a_reason()
    {
        var document = CreateDocument(RouteOf.Sequence(First, Second));
        document.Submit(Now);

        Assert.Throws<DomainException>(() => document.Reject(First, "  ", Now));
        document.Reject(First, "Помилка в даті наказу", Now);

        Assert.Equal(DocumentStatus.Rejected, document.Status);
        Assert.False(document.IsAwaitingSignatureFrom(Second));
    }

    [Fact]
    public void Rejected_document_without_signatures_restarts_the_whole_route()
    {
        var document = CreateDocument(RouteOf.Sequence(First, Second));
        document.Submit(Now);
        document.Reject(First, "Виправити", Now);

        document.Submit(Now.AddHours(1));

        Assert.Equal(DocumentStatus.InSigning, document.Status);
        Assert.All(document.Signers, static s => Assert.Equal(SignerStatus.Pending, s.Status));
    }

    [Fact]
    public void A_refusal_is_kept_when_the_document_is_sent_again_or_the_route_changes()
    {
        // Audit OBJ-10: a new route or a new submission erased that someone had refused, and why.
        var document = CreateDocument(RouteOf.Sequence(First, Second));
        document.Submit(Now);
        document.Reject(First, "Виправити дату", Now);
        document.Submit(Now.AddHours(1));
        document.Reject(First, "Дата досі хибна", Now.AddHours(2));

        document.SetRoute(RouteOf.Sequence(Second), Now.AddHours(3));
        document.Submit(Now.AddHours(3));

        Assert.Equal(
            [(First, "Виправити дату", Now), (First, "Дата досі хибна", Now.AddHours(2))],
            document.Refusals.Select(static r => (r.UserId, r.Reason, r.RefusedAt)));
        Assert.Equal([Second], document.Signers.Select(static s => s.UserId));
    }

    [Fact]
    public void Resubmission_keeps_signatures_on_the_unchanged_file()
    {
        var document = CreateDocument(RouteOf.Sequence(First, Second));
        document.Submit(Now);
        Sign(document, First);
        document.Reject(Second, "Додати підпис директора", Now);

        document.Submit(Now.AddHours(1));

        Assert.Equal(DocumentStatus.InSigning, document.Status);
        Assert.Equal(SignerStatus.Signed, document.Signers.Single(s => s.UserId == First).Status);
        Assert.False(document.IsAwaitingSignatureFrom(First));
        Assert.True(document.IsAwaitingSignatureFrom(Second));
        Assert.Single(document.Signatures);
    }

    [Fact]
    public void Replacing_the_file_removes_every_signature()
    {
        var document = CreateDocument(RouteOf.Sequence(First, Second));
        document.Submit(Now);
        Sign(document, First);
        document.Reject(Second, "Неправильний файл", Now);

        var removed = document.ReplaceFile(DocumentFile(), Author, Now);
        document.Submit(Now.AddHours(1));

        Assert.Single(removed);
        Assert.Empty(document.Signatures);
        Assert.All(document.Signers, static s => Assert.Equal(SignerStatus.Pending, s.Status));
        Assert.True(document.IsAwaitingSignatureFrom(First));
    }

    [Fact]
    public void Route_changes_remove_only_signatures_of_removed_signers()
    {
        var third = Guid.CreateVersion7();
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);
        Sign(document, First);
        document.Reject(Second, "Потрібен ще один підписант", Now);

        Assert.Empty(document.SetRoute(RouteOf.Parallel(First, Second, third), DateTimeOffset.UtcNow));
        Assert.Single(document.Signatures);

        var removed = document.SetRoute(RouteOf.Parallel(Second, third), DateTimeOffset.UtcNow);
        Assert.Single(removed);
        Assert.Empty(document.Signatures);
    }

    [Fact]
    public void A_returned_document_keeps_what_its_signers_were_sent_until_it_is_sent_again()
    {
        var document = CreateDocument(RouteOf.Sequence(First, Second));
        document.UpdateDetails("Чернетка", null, BuiltInDocumentTypes.Order, Author);
        Assert.Null(document.SentVersion);
        document.Submit(Now);
        document.Reject(First, "Невірна дата", Now);
        Assert.Null(document.SentVersion);

        var corrected = PdfFile();
        document.UpdateDetails("Виправлений наказ", "Новий опис", BuiltInDocumentTypes.Memo, Author);
        document.SetRoute(RouteOf.Parallel(Third), Now);
        document.ReplaceFile(corrected, Author, Now);

        var sent = document.SentVersion;
        Assert.NotNull(sent);
        Assert.Equal(("Чернетка", BuiltInDocumentTypes.Order, DocumentFile()), (sent.Title, sent.DocumentTypeId, sent.File));
        Assert.Equal([(First, 1, SignerStatus.Rejected, "Невірна дата"), (Second, 2, SignerStatus.Pending, null)], sent.Signers.OrderBy(static s => s.Order).Select(static s => (s.UserId, s.Stage, s.Status, s.Comment)));
        Assert.True(document.Uses(DocumentFile().StorageKey));

        document.Submit(Now.AddHours(1));
        Assert.Null(document.SentVersion);
        Assert.False(document.Uses(DocumentFile().StorageKey));
        Assert.True(document.Uses(corrected.StorageKey));
    }

    [Fact]
    public void A_withdrawn_draft_nobody_signed_keeps_no_sent_version()
    {
        var document = CreateDocument(RouteOf.Sequence(First, Second));
        document.Submit(Now);
        document.Withdraw(Author, Now);

        document.ReplaceFile(PdfFile(), Author, Now);

        Assert.Null(document.SentVersion);
    }

    [Fact]
    public void Resubmitting_when_everyone_already_signed_completes_the_document()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);
        Sign(document, First);
        document.Reject(Second, "Підписант не потрібен", Now);

        document.SetRoute(RouteOf.Parallel(First), DateTimeOffset.UtcNow);
        document.Submit(Now.AddHours(1));

        Assert.Equal(DocumentStatus.Signed, document.Status);
        Assert.NotNull(document.CompletedAt);
    }

    [Fact]
    public void Only_drafts_and_rejected_documents_can_be_edited()
    {
        var document = CreateDocument(RouteOf.Sequence(First, Second));
        document.UpdateDetails("Нова назва", "Опис", BuiltInDocumentTypes.Memo, Guid.CreateVersion7());
        Assert.Equal("Нова назва", document.Title);

        document.Submit(Now);
        Assert.False(document.IsEditable);
        Assert.Throws<DomainException>(() => document.UpdateDetails("Інша", null, BuiltInDocumentTypes.Order, document.OrganizationUnitId));
        Assert.Throws<DomainException>(() => document.ReplaceFile(DocumentFile(), Author, Now));
        Assert.Throws<DomainException>(() => document.SetRoute(RouteOf.Sequence(First), DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Pades_is_rejected_for_non_pdf_files()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);

        var error = Assert.Throws<DomainException>(() => document.AddSignature(
            First, SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-LT", KeyMediaType.File, SignatureFile(), Certificate(), Now, Now, null, SignatureCheck.Server, DocumentFile().Sha256));
        Assert.Contains("PDF", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Draft_without_signers_cannot_be_submitted()
    {
        var document = new Document("2026/000001", "Наказ", null, BuiltInDocumentTypes.Order, Author, Guid.CreateVersion7(), DocumentFile());

        Assert.Throws<DomainException>(() => document.Submit(Now));
    }

    [Fact]
    public void Signed_document_cannot_be_deleted_or_withdrawn()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);
        Sign(document, First);

        Assert.Throws<DomainException>(document.EnsureCanBeDeleted);
        Assert.Throws<DomainException>(() => document.Withdraw(Author, Now));
    }

    [Fact]
    public void Cumulative_signature_is_added_to_the_newest_version()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);
        var first = Sign(document, First);

        // A signature made on the original instead of the signed version would drop the first signature.
        Assert.Throws<DomainException>(() => document.AddSignature(
            Second, SignatureFormat.CAdES, SignaturePackaging.Detached, document.SignatureLevel, KeyMediaType.File, SignatureFile(), Certificate(), Now, Now.AddMinutes(1), null, SignatureCheck.Server, DocumentFile().Sha256));

        var second = Sign(document, Second);
        Assert.Equal(first.Id, second.BaseSignatureId);
        Assert.Same(second, document.LatestSignature);
        Assert.Equal(DocumentStatus.Signed, document.Status);
    }

    [Fact]
    public void Every_signer_signs_with_the_profile_of_the_route()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);

        Assert.Throws<DomainException>(() => Sign(document, First, SignatureFormat.AsicS));
        Assert.Throws<DomainException>(() => document.AddSignature(
            First, SignatureFormat.CAdES, SignaturePackaging.Detached, "T", KeyMediaType.File, SignatureFile(), Certificate(), Now, Now, null, SignatureCheck.Server, DocumentFile().Sha256));
        Sign(document, First);
    }

    [Fact]
    public void A_route_takes_only_a_format_that_gathers_every_signature()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));

        Assert.Throws<DomainException>(() => document.SetSignatureProfile(SignatureFormat.XAdES, SignaturePackaging.Detached, "B-LT"));

        // The signing library appends nothing to an ASiC-S container: each signature would be a container of its own.
        Assert.Throws<DomainException>(() => document.SetSignatureProfile(SignatureFormat.AsicS, SignaturePackaging.Enveloped, "XL-CSK"));
        Assert.Throws<DomainException>(() => document.SetSignatureProfile(SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-LT"));
        Assert.Throws<DomainException>(() => document.SetSignatureProfile(SignatureFormat.CAdES, SignaturePackaging.Detached, "B-X"));

        // CAdES takes the levels of CAdES (XL-CSK, XL, C, T, BES), never a baseline level of XAdES and PAdES.
        Assert.Throws<DomainException>(() => document.SetSignatureProfile(SignatureFormat.CAdES, SignaturePackaging.Detached, "B-LT"));
        document.SetSignatureProfile(SignatureFormat.CAdES, SignaturePackaging.Detached, "C");
        Assert.Equal("C", document.SignatureLevel);
        Assert.Throws<DomainException>(() => document.SetSignatureProfile((SignatureFormat)42, SignaturePackaging.Detached, "B-LT"));

        // Only CAdES has a choice of packaging.
        document.SetSignatureProfile(SignatureFormat.AsicE, SignaturePackaging.Detached, "B-LTA");
        Assert.Equal((SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-LTA"), (document.SignatureFormat, document.SignaturePackaging, document.SignatureLevel));
    }

    [Fact]
    public void Another_format_removes_the_chain_and_another_level_keeps_it()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);
        Sign(document, First);
        document.Reject(Second, "Інший формат", Now);

        Assert.Empty(document.SetSignatureProfile(SignatureFormat.CAdES, SignaturePackaging.Detached, "T"));
        Assert.Single(document.Signatures);
        Assert.Single(document.SetSignatureProfile(SignatureFormat.CAdES, SignaturePackaging.Enveloped, "T"));
        Assert.Empty(document.Signatures);
    }

    [Fact]
    public void Another_signature_inside_an_asic_container_removes_the_chain()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.SetSignatureProfile(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-LT");
        document.Submit(Now);
        Sign(document, First, SignatureFormat.AsicE);
        document.Reject(Second, "Інший підпис", Now);

        // Another XAdES level keeps the container; a CAdES level puts another signature inside it.
        Assert.Empty(document.SetSignatureProfile(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-B"));
        Assert.Single(document.Signatures);
        Assert.Single(document.SetSignatureProfile(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "XL"));
        Assert.Empty(document.Signatures);
    }

    [Fact]
    public void Every_format_offers_the_levels_of_diia()
    {
        Assert.Equal(["XL-CSK", "XL", "C", "T", "BES"], SignatureChain.LevelsOf(SignatureFormat.CAdES));
        Assert.Equal(["B-LTA", "B-LT", "B-T", "B-B"], SignatureChain.LevelsOf(SignatureFormat.XAdES));
        Assert.Equal(["B-LTA", "B-LT", "B-T", "B-B"], SignatureChain.LevelsOf(SignatureFormat.PAdES));
        Assert.Equal(["XL-CSK", "XL", "C", "T", "BES", "B-LTA", "B-LT", "B-T", "B-B"], SignatureChain.LevelsOf(SignatureFormat.AsicS));
        Assert.Equal(SignatureChain.LevelsOf(SignatureFormat.AsicS), SignatureChain.LevelsOf(SignatureFormat.AsicE));

        // Дія's defaults: CAdES-X Long with the CA's data, XAdES-B-LT and PAdES-B-LT; ASiC-E holds XAdES, ASiC-S CAdES.
        Assert.Equal("XL-CSK", SignatureChain.DefaultLevelOf(SignatureFormat.CAdES));
        Assert.Equal("XL-CSK", SignatureChain.DefaultLevelOf(SignatureFormat.AsicS));
        Assert.Equal("B-LT", SignatureChain.DefaultLevelOf(SignatureFormat.XAdES));
        Assert.Equal("B-LT", SignatureChain.DefaultLevelOf(SignatureFormat.PAdES));
        Assert.Equal("B-LT", SignatureChain.DefaultLevelOf(SignatureFormat.AsicE));
        Assert.Equal(SignatureFormat.CAdES, SignatureChain.InsideOf("BES"));
        Assert.Equal(SignatureFormat.XAdES, SignatureChain.InsideOf("B-LTA"));
        Assert.True(SignatureChain.IsLevelOf(SignatureFormat.AsicE, "T"));
        Assert.False(SignatureChain.IsLevelOf(SignatureFormat.PAdES, "XL"));
        Assert.False(SignatureChain.IsLevelOf(SignatureFormat.XAdES, "b-lt"));
    }

    [Fact]
    public void A_new_document_begins_with_the_default_of_cades()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));

        Assert.Equal((SignatureFormat.CAdES, "XL-CSK"), (document.SignatureFormat, document.SignatureLevel));
    }

    [Fact]
    public void A_corrected_route_keeps_what_the_author_left_out_of_the_signature()
    {
        var document = new Document("2026/000002", "Про графік", null, BuiltInDocumentTypes.Order, Author, Guid.CreateVersion7(), PdfFile());
        document.SetSignatureProfile(SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-LTA");

        document.ChooseSignature(null, null, "B-T");
        Assert.Equal((SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-T"), (document.SignatureFormat, document.SignaturePackaging, document.SignatureLevel));

        // A file that is no longer a PDF cannot keep PAdES: it gets the default format and its default level (CAdES has
        // no B-T), and keeps the packaging.
        document.ReplaceFile(DocumentFile(), Author, Now);
        document.ChooseSignature(null, null, null);
        Assert.Equal((SignatureFormat.CAdES, SignaturePackaging.Enveloped, "XL-CSK"), (document.SignatureFormat, document.SignaturePackaging, document.SignatureLevel));

        // A level the author chose stays when the format keeps it.
        document.ChooseSignature(null, null, "BES");
        document.ChooseSignature(null, SignaturePackaging.Detached, null);
        Assert.Equal((SignatureFormat.CAdES, SignaturePackaging.Detached, "BES"), (document.SignatureFormat, document.SignaturePackaging, document.SignatureLevel));
    }

    [Theory]
    [InlineData(SignatureFormat.CAdES, "XL-CSK")]
    [InlineData(SignatureFormat.AsicE, "XL")]
    [InlineData(SignatureFormat.AsicE, "B-T")]
    [InlineData(SignatureFormat.PAdES, "B-B")]
    public void A_document_for_the_EU_takes_only_what_can_be_validated_there(SignatureFormat format, string level)
    {
        var document = new Document("2026/000003", "Договір", null, BuiltInDocumentTypes.Order, Author, Guid.CreateVersion7(), PdfFile());

        Assert.Throws<DomainException>(() => document.SetSignatureProfile(format, SignaturePackaging.Enveloped, level, international: true));
        Assert.False(document.SignatureInternational);
        document.SetSignatureProfile(format, SignaturePackaging.Enveloped, level);
    }

    [Fact]
    public void A_document_for_the_EU_gets_a_format_and_a_level_that_suit_it()
    {
        var document = new Document("2026/000004", "Договір", null, BuiltInDocumentTypes.Order, Author, Guid.CreateVersion7(), PdfFile());
        document.SetSignatureProfile(SignatureFormat.CAdES, SignaturePackaging.Detached, "T");

        document.ChooseSignature(null, null, null, international: true);
        Assert.Equal((SignatureFormat.PAdES, "B-LT", true), (document.SignatureFormat, document.SignatureLevel, document.SignatureInternational));

        // What the author chose stays, the flag too; a file that is no PDF any more goes into a container.
        document.ChooseSignature(null, null, "B-LTA");
        Assert.Equal((SignatureFormat.PAdES, "B-LTA", true), (document.SignatureFormat, document.SignatureLevel, document.SignatureInternational));
        document.ReplaceFile(DocumentFile(), Author, Now);
        document.ChooseSignature(null, null, null);
        Assert.Equal((SignatureFormat.AsicE, "B-LTA", true), (document.SignatureFormat, document.SignatureLevel, document.SignatureInternational));

        document.ChooseSignature(null, null, null, international: false);
        Assert.Equal((SignatureFormat.AsicE, "B-LTA", false), (document.SignatureFormat, document.SignatureLevel, document.SignatureInternational));
    }

    [Fact]
    public void Signatures_made_before_the_choice_of_the_EU_are_removed()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.SetSignatureProfile(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-LT");
        document.Submit(Now);
        Sign(document, First, SignatureFormat.AsicE);
        document.Reject(Second, "Для партнера в ЄС", Now);

        // Nobody asked the key of the first signer for an algorithm that can be read abroad.
        Assert.Single(document.SetSignatureProfile(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-LT", international: true));
        Assert.Empty(document.Signatures);

        document.Submit(Now);
        Sign(document, First, SignatureFormat.AsicE);
        document.Reject(Second, "Інший рівень", Now);
        Assert.Empty(document.SetSignatureProfile(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-LTA", international: true));
        Assert.Empty(document.SetSignatureProfile(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-LTA"));
        Assert.Single(document.Signatures);
    }

    [Fact]
    public void Signing_turn_keeps_parallel_signers_in_order()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);

        var expiresAt = document.BeginSigning(First, Now);
        Assert.Equal(Now + SignatureChain.TurnDuration, expiresAt);
        Assert.True(document.IsSigningTurnHeldByOther(Second, Now));
        Assert.Throws<DomainException>(() => document.BeginSigning(Second, Now));
        Assert.Throws<DomainException>(() => Sign(document, Second));

        // Signing ends the turn; an abandoned turn simply expires.
        Sign(document, First);
        Assert.False(document.IsSigningTurnHeldByOther(Second, Now));
        document.BeginSigning(Second, Now);

        var other = CreateDocument(RouteOf.Parallel(First, Second));
        other.Submit(Now);
        other.BeginSigning(First, Now);
        Assert.False(other.IsSigningTurnHeldByOther(Second, expiresAt.AddSeconds(1)));
    }

    [Fact]
    public void A_renewed_turn_ends_after_its_longest_time_and_the_next_one_is_new_r3_c06()
    {
        var document = CreateDocument(RouteOf.Parallel(First, Second));
        document.Submit(Now);
        document.BeginSigning(First, Now);
        document.BeginSigning(First, Now.AddMinutes(9));
        document.BeginSigning(First, Now.AddMinutes(18));

        var end = Now + SignatureChain.LongestTurn;
        Assert.Equal(end, document.BeginSigning(First, Now.AddMinutes(27)));
        Assert.Equal(end, document.BeginSigning(First, Now.AddMinutes(29)));
        Assert.False(document.IsSigningTurnHeldByOther(Second, end));

        // The limit is of one turn, not of the person: the same signer may take a new one.
        Assert.Equal(end + SignatureChain.TurnDuration, document.BeginSigning(First, end));
        Assert.True(document.IsSigningTurnHeldByOther(Second, end));
    }

    [Fact]
    public void Removing_a_signer_restarts_a_cumulative_chain()
    {
        var document = new Document("2026/000001", "Про затвердження графіка", null, BuiltInDocumentTypes.Order, Author, Guid.CreateVersion7(), DocumentFile());
        document.SetRoute(RouteOf.Parallel(First, Second, Third), DateTimeOffset.UtcNow);
        document.Submit(Now);
        Sign(document, First);
        Sign(document, Second);
        document.Reject(Third, "Потрібні правки", Now);

        // The first signature lives inside the second signer's file too, so removing the second signer drops both.
        var removed = document.SetRoute(RouteOf.Parallel(First, Third), DateTimeOffset.UtcNow);

        Assert.Equal(2, removed.Count);
        Assert.Empty(document.Signatures);
    }

    private static Document CreateDocument(IReadOnlyList<RouteStage> stages)
    {
        var document = new Document("2026/000001", "Про затвердження графіка", null, BuiltInDocumentTypes.Order, Author, Guid.CreateVersion7(), DocumentFile());
        document.SetRoute(stages, DateTimeOffset.UtcNow);
        return document;
    }

    private static DocumentSignature Sign(Document document, Guid signer, SignatureFormat format = SignatureFormat.CAdES)
        => document.AddSignature(signer, format, document.SignaturePackaging, document.SignatureLevel, KeyMediaType.File, SignatureFile(), Certificate(), Now, Now.AddSeconds(document.Signatures.Count), SignatureChain.IsCumulative(format) ? document.LatestSignature?.Id : null, SignatureCheck.Server, DocumentFile().Sha256);

    private static StoredFile DocumentFile() => new("order.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", 1024, new string('a', 64), "documents/2026/10/" + new string('0', 32));

    private static StoredFile PdfFile() => new("order.pdf", "application/pdf", 1024, new string('c', 64), "documents/2026/10/" + new string('2', 32));

    private static StoredFile SignatureFile() => new("order.p7s", "application/pkcs7-signature", 2048, new string('b', 64), "signatures/2026/10/" + new string('1', 32));

    private static SignerCertificate Certificate() => new("Коваленко Марія Андріївна", null, "1234567899", "КНЕДП «Дія»", "5E984D526F82F38F", null, null);
}
