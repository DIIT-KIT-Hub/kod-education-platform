using ODC.Modules.Documents.Documents.Commands.AcknowledgeDocument;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintSignatureSheet;
using ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintVerificationProtocol;
using ODC.Modules.Documents.Documents.PrintedForms.Services;
using ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Commands.RevokeVerificationCode;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The sheets of a document the server prints: they say what the pages say, to whoever those pages open for.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class PrintedSheetsTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task The_sheet_of_signatures_says_who_signed_what_and_when()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerB);
        (await SignAsync(World.SignerA, id)).Ok();
        var document = await GetAsync(World.AuthorA, id);
        var signature = Assert.Single(document.Signatures);

        // The guest on the route reads the same sheet as the author.
        foreach (var session in new[] { Member(World.AuthorA), Guest(World.SignerB) })
        {
            var file = (await session.SendAsync(new PrintSignatureSheetQuery(id))).Ok();

            Assert.Equal((PrintedBlocks.FileName("signatures", document.RegistrationNumber) + ".pdf", "application/pdf"), (file.FileName, file.ContentType));
            var text = await SavedFiles.PdfTextAsync(file);
            AssertHolds(
                text,
                "Аркуш підписів",
                document.Title,
                "Додаток до паперової копії електронного документа",
                $"Реєстраційний номер {document.RegistrationNumber}",
                $"SHA-256 {document.File.Sha256}",
                "Статус На розгляді",
                World.SignerA.FullName,
                "Роль Підписує",
                "Час підписання 21.10.2026, 13:00",
                $"Серійний номер {signature.Certificate.SerialNumber}",
                $"Рівень підпису {SignatureNames.Of(signature.Format, signature.Level)}",
                "Перевірка Перевірено сервером: підпис, документ і кваліфікований сертифікат",
                "Цей папір — копія.");

            // Nobody made a public code, and nobody approved anything.
            Assert.DoesNotContain("/verify/", text, StringComparison.Ordinal);
            Assert.False(SavedFiles.Holds(text, "Погодження та ознайомлення"));
        }
    }

    [Fact]
    public async Task Whoever_does_not_see_the_document_gets_no_sheet()
    {
        var id = await RegisterAsync(submit: true, World.SignerA);
        (await SignAsync(World.SignerA, id)).Ok();

        foreach (var document in new[] { id, Guid.CreateVersion7() })
        {
            Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new PrintSignatureSheetQuery(document))).Failure());
            Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new PrintVerificationProtocolQuery(document))).Failure());
        }

        Assert.Equal(ErrorType.NotFound, (await Guest(World.SignerB).SendAsync(new PrintSignatureSheetQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Guest(World.SignerB).SendAsync(new PrintVerificationProtocolQuery(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.OutsiderA).SendAsync(new PrintSignatureSheetQuery(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.OutsiderA).SendAsync(new PrintVerificationProtocolQuery(id))).Failure());
    }

    [Fact]
    public async Task The_public_address_stands_on_the_sheet_while_its_code_is_in_force()
    {
        var id = await RegisterAsync(submit: true, World.SignerA);
        (await SignAsync(World.SignerA, id)).Ok();
        var code = (await Member(World.AuthorA).SendAsync(new CreateVerificationCodeCommand(id))).Ok();

        AssertHolds(await SheetAsync(World.SignerA, id), "Щоб перевірити документ, відскануйте QR-код або відкрийте адресу:", code.Address!);

        Assert.True((await Member(World.AuthorA).SendAsync(new RevokeVerificationCodeCommand(id))).IsSuccess);
        Assert.DoesNotContain("/verify/", await SheetAsync(World.SignerA, id), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_sheet_lists_the_approvals_and_the_acknowledgements()
    {
        var stages = new[] { RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve)), RouteOf.Stage((World.SignerA2.Id, ParticipantRole.Acknowledge)) };
        var id = (await Member(World.AuthorA).SendAsync(new CreateDocumentCommand("Наказ", null, BuiltInDocumentTypes.Order, World.World.AHr.Id, stages, Cades, true, Upload()))).Ok();
        var sent = (await GetAsync(World.AuthorA, id)).SubmittedAt!.Value;
        Assert.True((await Member(World.SignerA).SendAsync(new ApproveDocumentCommand(id, sent, null))).IsSuccess);
        Assert.True((await Member(World.SignerA2).SendAsync(new AcknowledgeDocumentCommand(id, sent))).IsSuccess);

        AssertHolds(
            await SheetAsync(World.AuthorA, id),
            "Документ ще ніхто не підписав.",
            "Погодження та ознайомлення",
            World.SignerA.FullName,
            "Погоджено",
            World.SignerA2.FullName,
            "Ознайомлено",
            "Час рішення 21.10.2026, 13:00");
    }

    [Fact]
    public async Task An_annulled_signature_is_counted_on_the_sheet_and_described_in_the_protocol()
    {
        var id = await RegisterAsync();
        (await SignAsync(World.SignerA, id)).Ok();
        await RefuseAsync(id, World.SignerA2);
        await CorrectAsync(id, "Інша назва", submit: true, World.SignerA2);

        AssertHolds(await SheetAsync(World.AuthorA, id), "Документ ще ніхто не підписав.", "Анульовано підписів після змін документа: 1");

        var protocol = await ProtocolAsync(World.AuthorA, id);
        AssertHolds(protocol, "Чинних підписів немає.", "Анульовані підписи", World.SignerA.FullName, "підписанта прибрано з маршруту");
    }

    [Fact]
    public async Task The_protocol_says_what_the_server_established_and_verifies_nothing_again()
    {
        var id = await RegisterAsync(submit: true, World.SignerA, World.SignerB);
        (await SignAsync(World.SignerA, id)).Ok();
        var document = await GetAsync(World.AuthorA, id);
        Pass(TimeSpan.FromDays(1));

        var file = (await Guest(World.SignerB).SendAsync(new PrintVerificationProtocolQuery(id))).Ok();

        Assert.Equal(PrintedBlocks.FileName("protocol", document.RegistrationNumber) + ".pdf", file.FileName);
        AssertHolds(
            await SavedFiles.PdfTextAsync(file),
            "Протокол перевірки",
            document.Title,
            "Що сервер кабінету встановив, коли отримав кожен підпис. Протокол складено 22.10.2026, 13:00, підписи повторно не перевірялися.",
            World.SignerA.FullName,
            "Отримано й перевірено",
            "Кваліфікована позначка часу в підписі, перевірена сервером",
            $"SHA-256 підписаного файлу {document.File.Sha256}");
    }

    [Fact]
    public async Task A_participant_prints_the_version_they_were_sent_while_the_author_corrects_it()
    {
        var id = await RegisterAsync();
        (await SignAsync(World.SignerA, id)).Ok();
        await RefuseAsync(id, World.SignerA2);
        await CorrectAsync(id, "Таємна чернетка", submit: false, World.SignerA, World.SignerA2);

        AssertHolds(await SheetAsync(World.AuthorA, id), "Таємна чернетка");
        foreach (var text in new[] { await SheetAsync(World.SignerA, id), await ProtocolAsync(World.SignerA, id) })
        {
            AssertHolds(text, "Наказ про відпустки");
            Assert.False(SavedFiles.Holds(text, "Таємна чернетка"));
        }
    }

    [Theory]
    [InlineData(null, "protocol")]
    [InlineData("2026/000001", "protocol-2026-000001")]
    [InlineData("ВХ-2026/12", "protocol-2026-12")]
    [InlineData("..\\x", "protocol-x")]
    public void A_sheet_is_named_by_the_letters_a_file_may_have(string? number, string expected) => Assert.Equal(expected, PrintedBlocks.FileName("protocol", number));

    [Theory]
    [InlineData(SignatureFormat.CAdES, "T", "CAdES-T")]
    [InlineData(SignatureFormat.CAdES, "XL", "CAdES-X Long")]
    [InlineData(SignatureFormat.PAdES, "B-LT", "PAdES-B-LT")]
    [InlineData(SignatureFormat.AsicE, "B-LT", "ASiC-E XAdES-B-LT")]
    [InlineData(SignatureFormat.PAdES, "T", "PAdES T")]
    [InlineData(SignatureFormat.XAdES, null, "XAdES")]
    public void A_signature_is_named_by_its_level(SignatureFormat format, string? level, string expected) => Assert.Equal(expected, SignatureNames.Of(format, level));

    /// <summary>
    /// Checks that a sheet says every one of the phrases.
    /// </summary>
    /// <param name="text">The text of the sheet.</param>
    /// <param name="phrases">The phrases.</param>
    private static void AssertHolds(string text, params string[] phrases)
        => Assert.All(phrases, phrase => Assert.True(SavedFiles.Holds(text, phrase), $"The sheet does not say «{phrase}»."));

    /// <summary>
    /// Prints the sheet of signatures.
    /// </summary>
    /// <param name="user">The reader.</param>
    /// <param name="id">The document.</param>
    /// <returns>Its text.</returns>
    private async Task<string> SheetAsync(User user, Guid id) => await SavedFiles.PdfTextAsync((await Member(user).SendAsync(new PrintSignatureSheetQuery(id))).Ok());

    /// <summary>
    /// Prints the protocol.
    /// </summary>
    /// <param name="user">The reader.</param>
    /// <param name="id">The document.</param>
    /// <returns>Its text.</returns>
    private async Task<string> ProtocolAsync(User user, Guid id) => await SavedFiles.PdfTextAsync((await Member(user).SendAsync(new PrintVerificationProtocolQuery(id))).Ok());
}
