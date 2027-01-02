using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.External.Commands.AddExternalSignature;
using ODC.Modules.Documents.Documents.External.Commands.ExternalSigningTurn;
using ODC.Modules.Documents.Documents.External.Commands.IdentifyExternalSigner;
using ODC.Modules.Documents.Documents.External.Commands.IssueExternalChallenge;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.External.Queries.GetExternalDocument;
using ODC.Modules.Documents.Documents.External.Queries.GetExternalSession;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Infrastructure.Validation;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.External;

/// <summary>
/// A person without an account whose certificate was issued in the EU (ADR 0015), through the real pipeline: they sign the
/// statement and the document in a program of their own, and are known by the identifier of their certificate.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class EuropeanSignerTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The address of the invited person.
    /// </summary>
    private const string Email = "signer@example.eu";

    /// <summary>
    /// The identifier the author names: what the subject of the certificate carries as its serial number.
    /// </summary>
    private const string Identifier = "PNOEE-38001085718";

    /// <summary>
    /// The invited person.
    /// </summary>
    private static readonly Invitee Partner = new("Mari Maasikas", Email, null, null, Identifier);

    /// <summary>
    /// The signature for the EU, with the format and the level the file's type gives.
    /// </summary>
    private static readonly SignatureChoiceDto ForTheEu = new(null, null, null, true);

    [Fact]
    public async Task A_person_with_a_certificate_issued_in_the_EU_signs_in_a_program_of_their_own()
    {
        World.ExternalSigning.European.Enabled = true;
        var id = (await Member(World.AuthorA).SendAsync(Route(submit: true))).Ok();
        await Stranger().Get<ExternalInvitations>().SettleAsync(id, Token);
        await EnterAsync(LetterCode());
        Assert.Equal(new ExternalVisitDto(ExternalStage.Identification, World.World.A.Name, false, false, true), (await Stranger().SendAsync(new GetExternalVisitQuery())).Ok());

        // The statement is a file of the route's format: here a PDF to sign in PAdES, for half an hour.
        var statement = (await Stranger().SendAsync(new IssueExternalChallengeCommand())).Ok();
        var pdf = Convert.FromBase64String(statement.Data);
        Assert.Equal((SignatureFormat.PAdES, "statement.pdf", "application/pdf"), (statement.Format, statement.FileName, statement.ContentType));
        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(pdf, 0, 5), StringComparison.Ordinal);
        Assert.InRange(statement.ExpiresAt - World.Clock.Now, TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(30));

        // The statement sent back as it came has no signature, and another file than it is not even checked.
        Assert.Equal("signature_unreadable", (await Stranger().SendAsync(new IdentifyExternalSignerCommand(statement.Challenge, Convert.ToBase64String(pdf)))).Error?.Code);
        var other = await Stranger().SendAsync(new IdentifyExternalSignerCommand(statement.Challenge, Signed("%PDF-1.4 other statement"u8.ToArray(), "EU-1")));
        Assert.Equal("signature_document_mismatch", other.Error?.Code);
        Assert.Equal(0, World.EuropeanSignatures.Asked);

        Remember((await Stranger().SendAsync(new IdentifyExternalSignerCommand(statement.Challenge, Signed(pdf, "EU-1")))).Ok());
        var proof = World.EuropeanSignatures.Last;
        Assert.Equal(new ExpectedSigner(null, null, EuropeanIdentifier: Identifier), proof?.Invited);
        Assert.True(proof is { Format: SignatureFormat.PAdES, AtReceipt: true, International: true, Enveloped: false });
        Assert.Equal(pdf, proof.Document.ToArray());
        Assert.Equal(pdf, (await World.Db.Set<ExternalProof>().AsNoTracking().SingleAsync(Token)).Statement);

        var document = (await Stranger().SendAsync(new GetExternalDocumentQuery())).Ok();
        Assert.True(document is { European: true, CanAct: true });

        // The document is signed with another certificate: a provider of remote signatures issues one for every signature,
        // and the identifier, not the certificate of the proof, names the person.
        var turn = (await Stranger().SendAsync(new BeginExternalTurnCommand())).Ok();
        var signed = ScriptedEuropeanSignatureVerifier.Signed("%PDF-1.4 document"u8.ToArray(), "EU-2");
        (await Stranger().SendAsync(new AddExternalSignatureCommand(
            turn.Profile.Format,
            turn.Profile.Packaging,
            turn.Profile.Level,
            KeyMediaType.File,
            new FileUpload(new MemoryStream(signed), "order.pdf", "application/pdf", signed.Length),
            turn.BaseSignatureId))).Ok();

        var evidence = World.EuropeanSignatures.Last;
        Assert.Equal(new ExpectedSigner(null, null, EuropeanIdentifier: Identifier), evidence?.Invited);
        var sent = (await World.Db.Set<Document>().AsNoTracking().SingleAsync(d => d.Id == id, Token)).SubmittedAt;
        Assert.Equal(sent - TimeSpan.FromMinutes(10), evidence?.NotBefore);

        // Kept as what it is: a key the cabinet never saw, trusted by the lists of the EU, with the tool's words in the trail.
        var signature = await World.Db.Set<DocumentSignature>().AsNoTracking().SingleAsync(Token);
        Assert.Equal((KeyMediaType.External, SignatureCheck.European, "Підписант EU-2"), (signature.KeyMedia, signature.Check, signature.InvitedName));
        Assert.Equal(DocumentStatus.Signed, (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok().Status);
        Assert.Contains("EU DSS: TOTAL_PASSED, QESig; trusted lists of", World.Audit.Entries.Single(static e => e.Action == AuditActions.ExternalSigned).Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Such_a_person_stands_only_on_a_route_for_the_EU_and_only_while_the_cabinet_takes_them()
    {
        // Off by default.
        Assert.Equal(EuropeanIdentifier.OffCode, (await Member(World.AuthorA).SendAsync(Route(submit: false))).Error?.Code);

        World.ExternalSigning.European.Enabled = true;
        Assert.Equal(EuropeanIdentifier.ProfileRequiredCode, (await Member(World.AuthorA).SendAsync(Route(submit: false) with { Signature = Cades })).Error?.Code);
        Assert.Equal(EuropeanIdentifier.ProfileRequiredCode, (await Member(World.AuthorA).SendAsync(Route(submit: true) with { Signature = Profile(SignatureFormat.PAdES) })).Error?.Code);

        // Switched off after the letter went out, the invitation opens nothing more.
        var id = (await Member(World.AuthorA).SendAsync(Route(submit: true))).Ok();
        await Stranger().Get<ExternalInvitations>().SettleAsync(id, Token);
        await EnterAsync(LetterCode());
        World.ExternalSigning.European.Enabled = false;
        Assert.Equal(EuropeanIdentifier.OffCode, (await Stranger().SendAsync(new IssueExternalChallengeCommand())).Error?.Code);
    }

    [Fact]
    public async Task What_the_validation_does_not_tell_counts_nothing_against_the_person_and_another_identifier_does()
    {
        World.ExternalSigning.European.Enabled = true;
        var id = (await Member(World.AuthorA).SendAsync(Route(submit: true))).Ok();
        await Stranger().Get<ExternalInvitations>().SettleAsync(id, Token);
        await EnterAsync(LetterCode());
        var statement = (await Stranger().SendAsync(new IssueExternalChallengeCommand())).Ok();
        var signed = Signed(Convert.FromBase64String(statement.Data), "EU-1");

        World.EuropeanSignatures.Refusal = EuropeanSignatureVerifier.Unavailable();
        var unavailable = await Stranger().SendAsync(new IdentifyExternalSignerCommand(statement.Challenge, signed));
        Assert.Equal((EuropeanSignatureVerifier.UnavailableCode, ErrorType.Unavailable), (unavailable.Error?.Code, unavailable.Error?.Type));

        World.EuropeanSignatures.Refusal = Error.Validation("Висновок засобу перевірки: INDETERMINATE.", EuropeanSignatureVerifier.NotConfirmedCode);
        Assert.Equal(EuropeanSignatureVerifier.NotConfirmedCode, (await Stranger().SendAsync(new IdentifyExternalSignerCommand(statement.Challenge, signed))).Error?.Code);
        Assert.Equal(0, (await World.Db.Set<ExternalInvitation>().AsNoTracking().SingleAsync(Token)).FailedProofs);

        // A certificate with another identifier is somebody else's key, counted like one.
        World.EuropeanSignatures.Refusal = Error.Validation("Цей ключ не належить особі, яку запросили підписати документ.", "certificate_other_person");
        Assert.Equal(IdentifyExternalSignerHandler.OtherKeyCode, (await Stranger().SendAsync(new IdentifyExternalSignerCommand(statement.Challenge, signed))).Error?.Code);
        Assert.Equal(1, (await World.Db.Set<ExternalInvitation>().AsNoTracking().SingleAsync(Token)).FailedProofs);

        // The statement still stands: the same file proves the person once the check answers.
        World.EuropeanSignatures.Refusal = null;
        Remember((await Stranger().SendAsync(new IdentifyExternalSignerCommand(statement.Challenge, signed))).Ok());
    }

    [Fact]
    public async Task The_statement_the_cabinet_writes_passes_its_own_verifier_once_signed_in_PAdES()
    {
        // The pipeline above runs with a scripted verifier; here the real one reads the very PDF the report service wrote, with a
        // signature added as a signing program adds it, and takes the trust from the tool's answer about that certificate.
        World.ExternalSigning.European.Enabled = true;
        var id = (await Member(World.AuthorA).SendAsync(Route(submit: true))).Ok();
        await Stranger().Get<ExternalInvitations>().SettleAsync(id, Token);
        await EnterAsync(LetterCode());
        var pdf = Convert.FromBase64String((await Stranger().SendAsync(new IssueExternalChallengeCommand())).Ok().Data);

        using var authority = new TestAuthority("EU QTSP CA");
        var name = new X500DistinguishedNameBuilder();
        name.AddCountryOrRegion("EE");
        name.AddCommonName("MAASIKAS,MARI");
        name.Add("2.5.4.5", Identifier, UniversalTagNumber.PrintableString);
        using var signer = authority.Issue(name.Build(), World.Clock.Now.AddHours(-1), World.Clock.Now.AddYears(1));
        var signed = SignedInAProgram(pdf, signer);
        World.European.IsConfigured = true;
        World.European.Answer = ScriptedEuropeanValidator.Done(
            "statement",
            new EuropeanFinding(new string('a', 64), EuropeanFinding.TotalPassed, Qualification: EuropeanFinding.QualifiedSignature, CertificateSha256: Convert.ToHexStringLower(SHA256.HashData(signer.RawData))));

        using var pdfInspection = new PdfInspection(PdfLimits.Default);
        using var xadesInspection = new XadesInspection(XadesLimits.Default);
        var verifier = new EuropeanSignatureVerifier(World.European, Options.Create(new EuropeanValidationOptions()), pdfInspection, xadesInspection);
        var evidence = new SignatureEvidence(
            SignatureFormat.PAdES,
            pdf,
            signed,
            null,
            World.Clock.Now.AddMinutes(-30),
            World.Clock.Now.AddMinutes(10),
            World.Clock.Now,
            string.Empty,
            AtReceipt: true,
            Invited: new ExpectedSigner(null, null, EuropeanIdentifier: Identifier));

        var verified = (await verifier.VerifyAsync(evidence, Token)).Ok();

        Assert.Equal((SignatureCheck.European, "MAASIKAS,MARI"), (verified.Signature.Check, verified.Signature.Certificate.SubjectFullName));
        Assert.Equal(signed, Assert.Single(World.European.Asked).Signed);

        // A byte of the statement changed after the signature is another file.
        var changed = (byte[])signed.Clone();
        changed[pdf.Length / 2] ^= 1;
        Assert.False((await verifier.VerifyAsync(evidence with { Signed = changed }, Token)).IsSuccess);
    }

    [Fact]
    public void The_author_names_either_the_numbers_or_the_identifier()
    {
        Assert.Equal(new Invitee("Mari", Email, null, null, Identifier), Invitee.Read("Mari", Email, null, null, $"  {Identifier} "));
        Assert.Throws<DomainException>(() => Invitee.Read("Mari", Email, "3000011113", null, Identifier));
        Assert.Throws<DomainException>(() => Invitee.Read("Mari", Email, null, "12345678", Identifier));
        Assert.Throws<DomainException>(() => Invitee.Read("Mari", Email, null, null, "ідентифікатор"));
        Assert.Throws<DomainException>(() => Invitee.Read("Mari", Email, null, null, "A"));
        Assert.Throws<DomainException>(() => Invitee.Read("Mari", Email, null, null, new string('A', EuropeanIdentifier.MaxLength + 1)));

        // The case of the letters decides nothing, anything else does.
        Assert.True(EuropeanIdentifier.Matches(" pnoee-38001085718 ", Identifier));
        Assert.False(EuropeanIdentifier.Matches("PNOEE-38001085719", Identifier));
        Assert.False(EuropeanIdentifier.Matches(null, Identifier));
    }

    /// <summary>
    /// A signed file as the page sends it with a statement.
    /// </summary>
    /// <param name="file">The file that was signed.</param>
    /// <param name="serial">The serial number of the certificate.</param>
    /// <returns>The file in base64.</returns>
    private static string Signed(byte[] file, string serial) => Convert.ToBase64String(ScriptedEuropeanSignatureVerifier.Signed(file, serial));

    /// <summary>
    /// Adds an invisible PAdES signature to a PDF of the cabinet's writer in an update of its own, as a signing program does:
    /// the catalog with the form, the field and the signature.
    /// </summary>
    /// <param name="pdf">The unsigned file.</param>
    /// <param name="signer">The certificate with its key.</param>
    /// <returns>The signed file.</returns>
    private static byte[] SignedInAProgram(byte[] pdf, X509Certificate2 signer)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var trailer = text[text.LastIndexOf("trailer", StringComparison.Ordinal)..];
        var root = int.Parse(trailer.Split("/Root ")[1].Split(' ')[0], CultureInfo.InvariantCulture);
        var info = int.Parse(trailer.Split("/Info ")[1].Split(' ')[0], CultureInfo.InvariantCulture);
        var at = PdfFixture.OffsetOf(text, root);
        var body = text[(text.IndexOf("obj\n", at, StringComparison.Ordinal) + 4)..text.IndexOf("\nendobj", at, StringComparison.Ordinal)];
        var field = PdfFixture.SizeOf(text);
        var update = PdfFixture.Append(
            text,
            string.Create(CultureInfo.InvariantCulture, $"/Root {root} 0 R /Info {info} 0 R"),
            [
                (root, string.Create(CultureInfo.InvariantCulture, $"{body[..body.LastIndexOf(">>", StringComparison.Ordinal)]}/AcroForm << /Fields [{field} 0 R] /SigFlags 3 >> >>")),
                (field, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature1) /Rect [0 0 0 0] /V {field + 1} 0 R >>")),
                (field + 1, $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {PdfFixture.ByteRange} /Contents <{new string('0', 16384)}> >>"),
            ]);
        var (bytes, range) = PdfFixture.Sign(update);
        byte[] covered = [.. bytes.AsSpan(0, range.FirstLength), .. bytes.AsSpan(range.SecondOffset)];
        Encoding.ASCII.GetBytes(Convert.ToHexString(SignedElsewhere.Cades(covered, detached: true, signer))).CopyTo(bytes, range.FirstLength + 1);
        return bytes;
    }

    /// <summary>
    /// A document (a PDF) whose route asks the person alone, signed for the EU.
    /// </summary>
    /// <param name="submit">Whether it is sent at once.</param>
    /// <returns>The command.</returns>
    private CreateDocumentCommand Route(bool submit)
        => Create([], submit) with { Stages = [new RouteStage([new RouteParticipant(Guid.Empty, ParticipantRole.Sign, Invitee: Partner)])], Signature = ForTheEu };

    /// <summary>
    /// A visitor: nobody is signed in, and the cookie of the visit travels with the request.
    /// </summary>
    /// <returns>The session.</returns>
    private DocumentWorld.Session Stranger()
    {
        Dated.ChangeTracker.Clear();
        return World.As(null, Dated, new HashSet<string>(StringComparer.Ordinal), OrganizationAccess.Anonymous);
    }

    /// <summary>
    /// The code of the newest letter to the invited person.
    /// </summary>
    /// <returns>The code.</returns>
    private string LetterCode()
    {
        var text = World.World.Emails.Sent.Last(static m => m.To == Email).Text;
        return text[(text.IndexOf("/sign#", StringComparison.Ordinal) + "/sign#".Length)..].Split('\n')[0].Trim();
    }

    /// <summary>
    /// Enters a code as the page does.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>A task.</returns>
    private async Task EnterAsync(string code)
    {
        var hash = InvitationCode.Read(code)!.Hash;
        var invitation = await Stranger().Get<ExternalDesk>().FindByCodeAsync(hash, Token);
        Assert.NotNull(invitation);
        Remember(Stranger().Get<ExternalSessions>().Begin(World.World.A.Id, invitation.Value, hash));
    }

    /// <summary>
    /// Keeps a visit as the browser keeps its cookie.
    /// </summary>
    /// <param name="session">The visit.</param>
    private void Remember(ExternalSession session)
    {
        var sessions = Stranger().Get<ExternalSessions>();
        var answer = new DefaultHttpContext();
        sessions.Write(answer, session);
        var next = new DefaultHttpContext();
        next.Request.Headers.Cookie = answer.Response.Headers.SetCookie.ToString().Split(';')[0];
        Assert.Equal(session, sessions.Read(next));
        World.Requests.HttpContext = next;
    }
}
