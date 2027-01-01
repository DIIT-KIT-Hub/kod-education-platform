using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// What a document refuses, by itself: decisions nobody asked for, signatures that do not fit the route or the file, changes, deletions and
/// registrations that come too late, and what its package refuses as a whole.
/// </summary>
public sealed class DocumentRefusalRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Author = Guid.NewGuid();
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();
    private static readonly Guid Stranger = Guid.NewGuid();
    private static readonly string Digest = new('a', 64);

    [Fact]
    public void Nobody_decides_what_they_were_not_asked()
    {
        var document = Sent(RouteOf.Sequence(First, Second));

        Refuses("не очікує Вашого підпису", () => document.BeginSigning(Stranger, Now));
        Refuses("не очікує Вашого підпису", () => Sign(document, Second));
        Refuses("не очікує від Вас", () => Sign(document, First, seal: new SealOwner("14360570", "Міська рада")));
        Refuses("не очікує Вашого рішення", () => document.Reject(Stranger, "Ні", Now));
        Refuses("не очікує Вашого погодження", () => document.Approve(First, null, Now));
        Refuses("не очікує Вашого погодження", () => document.DeclineApproval(First, "Ні", Now));
        Refuses("не очікує Вашого ознайомлення", () => document.Acknowledge(First, Now));
        Assert.False(document.IsAwaiting(First, ParticipantRole.Inform));
        Assert.Equal(DocumentStatus.InSigning, document.Status);
    }

    [Fact]
    public void A_signature_fits_the_route_the_file_and_the_newest_version()
    {
        var document = Sent(RouteOf.Parallel(First, Second));

        Refuses("лише для PDF", () => Sign(document, First, SignatureFormat.PAdES));
        Refuses("які задав автор", () => Sign(document, First, SignatureFormat.AsicE));
        Refuses("які задав автор", () => Sign(document, First, packaging: SignaturePackaging.Enveloped));
        Refuses("які задав автор", () => Sign(document, First, level: SignatureChain.CadesBasic));
        Assert.Throws<DomainException>(() => Sign(document, First, sha256: new string('b', 64)));
        Refuses("інший підписант", () => Sign(document, First, basedOn: Guid.NewGuid()));

        _ = document.BeginSigning(Second, Now);
        Refuses("підписує інший підписант", () => Sign(document, First));
        Refuses("підписує інший підписант", () => document.BeginSigning(First, Now));
        Refuses("підписує підписант", () => document.Withdraw(Author, Now));
        document.EndSigning(First);
        Assert.True(document.IsSigningTurnHeldByOther(First, Now));

        _ = Sign(document, Second);
        Assert.False(document.IsSigningTurnHeldByOther(First, Now));
        Refuses("уже має підписи", () => document.Withdraw(Author, Now));
    }

    [Fact]
    public void A_profile_of_signatures_is_one_the_cabinet_knows()
    {
        var document = Draft(RouteOf.Sequence(First));

        Refuses("Оберіть формат", () => document.SetSignatureProfile((SignatureFormat)99, SignaturePackaging.Enveloped, "B-LT"));
        Refuses("Оберіть рівень", () => document.SetSignatureProfile(SignatureFormat.CAdES, SignaturePackaging.Enveloped, "B-LT"));
        Refuses("Оберіть розміщення", () => document.SetSignatureProfile(SignatureFormat.CAdES, (SignaturePackaging)99, "XL"));
        Refuses("у ЄС", () => document.SetSignatureProfile(SignatureFormat.AsicE, SignaturePackaging.Enveloped, "B-T", international: true));
    }

    [Fact]
    public void Only_what_waits_to_be_sent_is_sent()
    {
        var document = Draft(RouteOf.Sequence(First));
        document.MakeFrom(new DocumentSource(null, "<p>Наказую</p>"));
        Refuses("ще не сформовано", () => document.Submit(Now));

        document.AcceptComposition(Digest);
        Assert.True(document.IsComposedFrom(Digest));
        Assert.False(document.IsComposedFrom("other"));
        document.Submit(Now);
        Refuses("лише чернетку", () => document.Submit(Now));
        Refuses("Змінювати можна", () => document.MakeFrom(DocumentSource.None));
        Refuses("лише архівний", document.Restore);
        Refuses("Архівувати можна", document.Archive);
    }

    [Fact]
    public void A_document_comes_from_one_source_and_forgets_the_former_one()
    {
        var document = Draft(RouteOf.Sequence(First));
        Refuses("щось одне", () => document.MakeFrom(new DocumentSource(Guid.NewGuid(), "<p>Текст</p>")));
        Assert.False(document.IsComposedFrom(Digest));
        Assert.Throws<InvalidOperationException>(() => document.AcceptComposition(Digest));
        document.AwaitNewFile();
        Assert.False(document.AwaitsFile);

        document.MakeFrom(new DocumentSource(Guid.NewGuid(), null));
        document.AcceptComposition(Digest);
        document.AwaitNewFile();
        Assert.False(document.AwaitsFile);
        document.MakeFrom(DocumentSource.None);
        Assert.Equal((false, null), (document.IsComposed, document.ComposedFrom));
    }

    [Fact]
    public void What_was_decided_or_registered_is_archived_and_never_deleted()
    {
        var approved = Sent([RouteOf.Stage((First, ParticipantRole.Approve))]);
        approved.Approve(First, null, Now);
        Refuses("Погоджений документ", approved.EnsureCanBeDeleted);

        var signed = Sent(RouteOf.Sequence(First));
        var signature = Sign(signed, First);
        Refuses("із підписами", signed.EnsureCanBeDeleted);
        Assert.True(signed.Uses(signed.File.StorageKey));
        Assert.True(signed.Uses(signature.File.StorageKey));
        Assert.False(signed.Uses("documents/other"));

        var registered = Draft(RouteOf.Sequence(First), number: null);
        registered.Register(Stamp(), null);
        Refuses("Зареєстрований документ", registered.EnsureCanBeDeleted);
        Assert.True(registered.CanBeArchived);
        registered.Archive();
        registered.Restore();
        Assert.Equal(DocumentStatus.Draft, registered.Status);

        var refused = Sent(RouteOf.Sequence(First));
        refused.Reject(First, "Ні", Now);
        refused.Archive();
        Refuses("Архівний документ", () => refused.EnsureRegistrable(DocumentFlow.Internal));
    }

    [Fact]
    public void A_document_is_registered_once_in_a_journal_of_its_direction()
    {
        var document = Draft(RouteOf.Sequence(First), number: null);
        document.FollowType(DocumentFlow.Outgoing);
        Refuses("іншого напряму", () => document.Register(Stamp(DocumentFlow.Incoming), null));

        document.Register(Stamp(), null);
        Assert.Equal(("12/01-10", DocumentFlow.Internal), (document.RegistrationNumber, document.Flow));
        Refuses("уже зареєстровано", () => document.Register(Stamp(), null));
        document.FollowType(DocumentFlow.Outgoing);
        Assert.Equal(DocumentFlow.Internal, document.Flow);
        Assert.Throws<InvalidOperationException>(() => document.TakeNumber("13"));
        Assert.False(document.MayBeRegistered);
        Assert.False(document.AwaitsRegistration);

        var incoming = Draft(RouteOf.Sequence(First), number: null);
        incoming.MarkIncoming();
        incoming.FollowType(DocumentFlow.Outgoing);
        incoming.Register(Stamp(DocumentFlow.Incoming), null);
        Refuses("вхідного документа", () => incoming.ReplaceFile(File(), Author, Now));
        Refuses("вхідного документа", () => incoming.MakeFrom(new DocumentSource(null, "<p>Текст</p>")));
    }

    [Fact]
    public void A_number_printed_in_the_file_stays()
    {
        var document = Draft(RouteOf.Sequence(First));
        document.MakeFrom(new DocumentSource(null, "<p>Наказую</p>"));
        document.AcceptComposition(Digest);
        document.Submit(Now);
        Assert.False(document.MayBeRegistered);
        Refuses("вже надруковано", () => document.Register(Stamp(), null));

        // Before it is sent the number may still change, and the file is made anew with it.
        document.Withdraw(Author, Now);
        document.Register(Stamp(), null);
        Assert.True(document.AwaitsFile);
    }

    [Fact]
    public void Only_a_completed_document_is_annulled_and_only_by_its_act()
    {
        var draft = Draft(RouteOf.Sequence(First));
        Refuses("Анулювати можна", () => draft.BeginAnnulment(Guid.NewGuid(), Now));
        Assert.Throws<InvalidOperationException>(() => draft.EndAnnulment(Now));
        Assert.Throws<InvalidOperationException>(() => draft.BecomeAnnulled(Now));

        var signed = Sent(RouteOf.Sequence(First));
        _ = Sign(signed, First);
        Assert.Throws<InvalidOperationException>(() => signed.BecomeAnnulled(Now));
        Assert.Throws<InvalidOperationException>(() => signed.MakeAnnulmentOf(draft, "Помилка"));

        draft.MakeAnnulmentOf(signed, "Помилка");
        signed.BeginAnnulment(draft.Id, Now);
        Refuses("Триває анулювання", signed.Archive);
        Refuses("Анулювати можна", () => signed.BeginAnnulment(draft.Id, Now));
        Refuses("не можна видалити", draft.EnsureCanBeDeleted);
        Refuses("лише разом із документом", draft.Archive);
        Refuses("лише разом із документом", () => new DocumentPackage(draft, []).Restore());

        // A withdrawn act stops and the document stays in force.
        draft.Submit(Now);
        draft.Withdraw(Author, Now);
        Assert.Equal(DocumentStatus.Rejected, draft.Status);
        signed.EndAnnulment(Now);
        Assert.True(signed.MayBeAnnulled);

        signed.BeginAnnulment(draft.Id, Now);
        new DocumentPackage(signed, []).BecomeAnnulled(Author, Now);
        Refuses("Анульований документ", signed.EnsureCanBeDeleted);
        Refuses("Анульований документ", () => signed.EnsureRegistrable(DocumentFlow.Internal));
        signed.Archive();
        Assert.Equal(DocumentStatus.Annulled, signed.ArchivedFrom);
    }

    [Fact]
    public void A_package_is_whole_and_names_the_annex_that_refuses()
    {
        var main = Draft(RouteOf.Sequence(First));
        var annex = Draft(RouteOf.Sequence(First), "Кошторис");
        Assert.Throws<ArgumentException>(() => new DocumentPackage(main, [annex]));

        annex.Join(main, 1, Now);
        main.CountAnnexes(1);
        Assert.Throws<ArgumentException>(() => new DocumentPackage(main, []));
        Assert.Throws<ArgumentException>(() => new DocumentPackage(annex, []));
        Refuses("власних додатків", () => annex.Join(main, 2, Now));
        Refuses("лише завантажити", () => annex.MakeFrom(new DocumentSource(null, "<p>Текст</p>")));
        Refuses("разом з основним", () => annex.Register(Stamp(), null));

        var package = new DocumentPackage(main, [annex]);
        Refuses("Архівувати можна", package.Archive);
        package.Submit(Now);
        Refuses("Змінювати можна", () => new DocumentPackage(main, [annex]).FollowMain(Now));
        package.Withdraw(Author, Now);
        Assert.All(package.Documents, static d => Assert.Equal(DocumentStatus.Draft, d.Status));
        Assert.True(package.CanBeDeleted);
        package.EnsureCanBeDeleted();
    }

    [Fact]
    public void One_refusal_stops_the_whole_package_also_where_the_person_has_signed()
    {
        var (main, annex) = (Draft(RouteOf.Sequence(First, Second)), Draft(RouteOf.Sequence(First), "Кошторис"));
        annex.Join(main, 1, Now);
        main.CountAnnexes(1);
        var package = new DocumentPackage(main, [annex]);
        package.Submit(Now);
        _ = Sign(main, First);
        package.AfterSignature(First, Now);
        Assert.True(package.IsPartlyDecided(First));
        Assert.False(package.IsDecided(First));
        Assert.False(package.CanReassign(First, Stranger, Now));
        Refuses("не можна замінити", () => package.Reassign(First, Stranger, Author, Now));

        package.Reject(First, "Кошторис не сходиться", Now);

        Assert.All(package.Documents, static d => Assert.Equal(DocumentStatus.Rejected, d.Status));
        Assert.True(package.IsDecided(First));
        Refuses("не очікує Вашого рішення", () => package.Reject(First, "Ще раз", Now));
    }

    [Fact]
    public void A_step_is_handed_over_only_while_it_waits_and_nobody_signs()
    {
        var document = Sent(RouteOf.Sequence(First, Second));
        var package = new DocumentPackage(document, []);

        Assert.False(package.CanReassign(First, First, Now));
        Assert.False(package.CanReassign(First, Second, Now));
        Assert.False(package.CanReassign(Stranger, Author, Now));
        _ = document.BeginSigning(First, Now);
        Assert.False(package.CanReassign(First, Stranger, Now));
        document.EndSigning(First);

        package.Reassign(First, Stranger, Author, Now);
        Assert.True(document.IsAwaitingSignatureFrom(Stranger));
        Assert.False(new DocumentPackage(Draft(RouteOf.Sequence(First)), []).CanReassign(First, Stranger, Now));
    }

    [Fact]
    public void A_group_is_asked_when_its_stage_opens_and_one_of_it_acts()
    {
        var group = new RouteAddress(RouteSourceKind.Group, Guid.NewGuid(), null, "Комісія");
        var document = Sent([new RouteStage([new RouteParticipant(Guid.Empty, ParticipantRole.Approve, group)]), RouteOf.Stage((First, ParticipantRole.Sign))]);
        var package = new DocumentPackage(document, []);
        Assert.Equal(group, Assert.Single(package.ReachedAddresses).Address);

        // The only person of the group stands on the route already: nobody is left to act for it.
        Assert.False(package.Resolve(group, [First], Now));
        Assert.False(package.Resolve(group, [], Now));
        package.ReportUnfilled(group, Now);
        package.ReportUnfilled(group with { SourceId = Guid.NewGuid() }, Now);

        Assert.True(package.Resolve(group, [First, Second, Stranger], Now));
        Assert.Throws<InvalidOperationException>(() => package.Resolve(group, [Second], Now));
        package.Approve(Second, "Згода", Now);

        Assert.Equal(SignerStatus.Superseded, document.Signers.Single(static s => s.UserId == Stranger).Status);
        Assert.True(document.IsAwaitingSignatureFrom(First));
    }

    /// <summary>
    /// A draft.
    /// </summary>
    /// <param name="route">Its route.</param>
    /// <param name="title">Its title.</param>
    /// <param name="number">Its number.</param>
    /// <returns>The draft.</returns>
    private static Document Draft(IReadOnlyList<RouteStage> route, string title = "Про графік", string? number = "2026/000001")
    {
        var document = new Document(number, title, null, BuiltInDocumentTypes.Order, Author, Guid.NewGuid(), File());
        _ = document.SetRoute(route, Now);
        return document;
    }

    /// <summary>
    /// A document under way.
    /// </summary>
    /// <param name="route">Its route.</param>
    /// <returns>The document.</returns>
    private static Document Sent(IReadOnlyList<RouteStage> route)
    {
        var document = Draft(route);
        document.Submit(Now);
        return document;
    }

    /// <summary>
    /// Adds a signature that fits the document, but for what the test names.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="signer">Who signs.</param>
    /// <param name="format">The format, when another one.</param>
    /// <param name="packaging">The packaging, when another one.</param>
    /// <param name="level">The level, when another one.</param>
    /// <param name="sha256">The signed file, when another one.</param>
    /// <param name="basedOn">The version signed, when another one.</param>
    /// <param name="seal">Whose seal it is.</param>
    /// <returns>The signature.</returns>
    private static DocumentSignature Sign(
        Document document,
        Guid signer,
        SignatureFormat? format = null,
        SignaturePackaging? packaging = null,
        string? level = null,
        string? sha256 = null,
        Guid? basedOn = null,
        SealOwner? seal = null)
        => document.AddSignature(
            signer,
            format ?? document.SignatureFormat,
            packaging ?? document.SignaturePackaging,
            level ?? document.SignatureLevel,
            KeyMediaType.File,
            new StoredFile("order.p7s", "application/pkcs7-signature", 2048, new string('c', 64), $"signatures/{Guid.NewGuid():N}"),
            new SignerCertificate("Коваленко Марія Андріївна", null, "1234567899", "КНЕДП", "5E984D526F82F38F", null, null),
            Now,
            Now,
            basedOn ?? document.LatestSignature?.Id,
            SignatureCheck.Server,
            sha256 ?? document.File.Sha256,
            seal: seal);

    /// <summary>
    /// A file that is no PDF.
    /// </summary>
    /// <returns>The file.</returns>
    private static StoredFile File() => new("order.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", 1024, Digest, $"documents/{Guid.NewGuid():N}");

    /// <summary>
    /// What a journal gives a document.
    /// </summary>
    /// <param name="flow">The direction of the journal.</param>
    /// <returns>The index and the day.</returns>
    private static RegistrationStamp Stamp(DocumentFlow flow = DocumentFlow.Internal) => new(Guid.NewGuid(), flow, 2026, 12, "12/01-10", new DateOnly(2026, 10, 25));

    /// <summary>
    /// Asserts that a change is refused.
    /// </summary>
    /// <param name="words">What the refusal says.</param>
    /// <param name="change">The change.</param>
    private static void Refuses(string words, Action change)
        => Assert.Contains(words, Assert.Throws<DomainException>(change).Message, StringComparison.Ordinal);
}
