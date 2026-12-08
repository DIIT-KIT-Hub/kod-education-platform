using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.PublicApi;
using ODC.Modules.Documents.Signing.Commands.DeleteSignedFile;
using ODC.Modules.Documents.Signing.Commands.SaveSignedFile;
using ODC.Modules.Documents.Signing.Queries.DownloadSignedFile;
using ODC.Modules.Documents.Signing.Queries.ListSignedFiles;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Organizations.Contracts.Dtos;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// The files signed with the file signing tool: kept for their signer with what the server read from the signature,
/// within the quotas, audited, counted and seen by nobody else.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class SignedFileTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_signature_holding_its_file_is_verified_kept_alone_listed_audited_and_counted()
    {
        var id = (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Enveloped, "B-LT", ("C:\\Users\\me\\contract.pdf", "%PDF contract"))).Ok();

        var list = (await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok();
        var file = Assert.Single(list.Files.Items);
        Assert.Equal(id, file.Id);
        Assert.Equal("contract.pdf", file.Title);
        Assert.Equal("contract.pdf.p7s", file.SignatureFileName);
        Assert.Equal("B-LT", file.Level);
        Assert.Equal(SignatureCheck.Server, file.Check);
        Assert.Null(file.Unverified);
        Assert.Equal("Підписант S1", file.SignerName);
        Assert.Equal(DocumentWorld.Start, file.SignedAt);
        Assert.Empty(file.Originals);
        Assert.Equal(file.TotalSize, list.UsedBytes);
        Assert.Equal(World.Signing.SignedFiles.PersonQuota(), list.QuotaBytes);

        // The server checked the uploaded file itself, as the person who signed it.
        Assert.Equal("%PDF contract", Encoding.UTF8.GetString(World.Verifier.Last!.Document.Span));
        Assert.Equal("Литвин", World.Verifier.Last.LastName);
        Assert.Single(World.Files.In("signed"));

        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.FilesSigned);
        Assert.Equal(id.ToString(), entry.EntityId);
        Assert.Equal("contract.pdf: CAdES B-LT, Server", entry.Details);

        var counts = await World.As(World.ToolUser).Get<DocumentFacts>().CountAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, Assert.Single(counts, static c => c.Kind == ContentKinds.SignedFiles).Count);
    }

    [Fact]
    public async Task A_detached_signature_keeps_its_file_and_only_the_owner_downloads_them()
    {
        var id = (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("act.docx", "act"))).Ok();
        var file = Assert.Single((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().Files.Items);
        var original = Assert.Single(file.Originals);
        Assert.Equal("act.docx", original.FileName);

        var signature = (await World.As(World.ToolUser).SendAsync(new GetSignedFileQuery(id, null))).Ok();
        Assert.Equal("act.docx.p7s", signature.FileName);
        var kept = (await World.As(World.ToolUser).SendAsync(new GetSignedFileQuery(id, original.Id))).Ok();
        using (var reader = new StreamReader(kept.Content))
        {
            Assert.Equal("act", await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
        }

        // Nobody else sees it, not even a manager of documents.
        Assert.Equal(ErrorType.NotFound, (await World.As(World.RegistrarA, permissions: new HashSet<string>([Permissions.Signing.Use, Permissions.Documents.Manage])).SendAsync(new GetSignedFileQuery(id, null))).Failure());
        Assert.Empty((await World.As(World.RegistrarA, permissions: new HashSet<string>([Permissions.Signing.Use])).SendAsync(new ListSignedFilesQuery())).Ok().Files.Items);
    }

    [Fact]
    public async Task A_signature_the_server_cannot_accept_as_the_signers_is_kept_as_not_verified_with_the_reason()
    {
        World.Verifier.Refusal = Error.Validation("Сертифікат видано іншій особі.", "certificate_other_person");

        var id = (await SaveAsync(SignatureFormat.PAdES, SignaturePackaging.Enveloped, null, ("order.pdf", "%PDF order"))).Ok();

        var file = Assert.Single((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().Files.Items);
        Assert.Equal(id, file.Id);
        Assert.Null(file.Check);
        Assert.Equal("certificate_other_person", file.Unverified);
        Assert.Null(file.SignerName);
        Assert.Contains("не перевірено (certificate_other_person)", Assert.Single(World.Audit.Entries).Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_upload_that_is_no_signature_of_its_file_is_refused_and_leaves_nothing_behind()
    {
        World.Verifier.Refusal = Error.Validation("Підпис не відповідає документу.", "signature_document_mismatch");

        var result = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"));

        Assert.Equal("signature_document_mismatch", result.Error?.Code);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Audit.Entries);
    }

    [Fact]
    public async Task A_pdf_with_a_broken_document_time_stamp_is_refused_and_one_of_an_unknown_authority_kept_unverified()
    {
        World.Verifier.Refusal = Error.Validation("Позначка часу документа пошкоджена або не відповідає файлу.", "signature_timestamp");
        var broken = await SaveAsync(SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-LTA", ("order.pdf", "%PDF order"));
        Assert.Equal("signature_timestamp", broken.Error?.Code);
        Assert.Empty(World.Files.Stored);

        World.Verifier.Refusal = Error.Validation("Позначку часу документа видав не довірений надавач позначок часу.", "signature_timestamp_untrusted");
        var id = (await SaveAsync(SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-LTA", ("order.pdf", "%PDF order"))).Ok();
        var file = Assert.Single((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().Files.Items);
        Assert.Equal(id, file.Id);
        Assert.Equal("signature_timestamp_untrusted", file.Unverified);
    }

    [Fact]
    public async Task A_pdf_the_server_is_too_busy_to_check_is_not_kept_as_not_verified()
    {
        World.Verifier.Refusal = new Error(DocumentSignatureVerifier.BusyCode, "Сервер зараз перевіряє багато PDF. Спробуйте ще раз за хвилину.", ErrorType.Unavailable);

        var result = await SaveAsync(SignatureFormat.PAdES, SignaturePackaging.Enveloped, null, ("order.pdf", "%PDF order"));

        Assert.Equal(ErrorType.Unavailable, result.Failure());
        Assert.Equal(DocumentSignatureVerifier.BusyCode, result.Error?.Code);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Audit.Entries);
    }

    [Fact]
    public async Task A_signature_of_several_files_is_kept_unverified_with_every_file_beside_a_detached_one()
    {
        await SaveAsync(SignatureFormat.XAdES, SignaturePackaging.Detached, "B-B", ("a.txt", "a"), ("b.txt", "bb"));

        var file = Assert.Single((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery { Search = "B.TXT" })).Ok().Files.Items);
        Assert.Equal("a.txt, b.txt", file.Title);
        Assert.Equal(2, file.FileCount);
        Assert.Equal("signature.xml", file.SignatureFileName);
        Assert.Equal("signature_unverifiable", file.Unverified);
        Assert.Equal(["a.txt", "b.txt"], file.Originals.Select(static o => o.FileName));
        Assert.Equal(3, World.Files.In("signed").Count);
        Assert.Empty((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery { Search = "nothing" })).Ok().Files.Items);
    }

    [Fact]
    public async Task The_quota_of_a_person_refuses_what_does_not_fit_and_the_limit_of_one_upload_holds()
    {
        World.Signing.SignedFiles.PersonQuotaMegabytes = 1;
        World.Signing.SignedFiles.MaxFilesMegabytes = 1;
        var half = new string('x', 600 * 1024);

        Assert.True((await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("one.txt", half))).IsSuccess);
        var stored = World.Files.Stored.Count;

        var over = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("two.txt", half));
        Assert.Equal(ErrorType.Conflict, over.Failure());
        Assert.Equal("signed_files_quota", over.Error?.Code);
        Assert.Equal(stored, World.Files.Stored.Count);

        // An enveloped signature keeps no copy of the file: only the signature counts.
        Assert.True((await SaveAsync(SignatureFormat.AsicS, SignaturePackaging.Enveloped, null, ("three.txt", half))).IsSuccess);

        var big = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Enveloped, null, ("big.txt", new string('x', 1100 * 1024)));
        Assert.Equal("file_too_large", big.Error?.Code);
    }

    [Fact]
    public async Task The_owner_deletes_a_signed_file_with_its_files_and_nobody_else_can()
    {
        var id = (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"))).Ok();

        Assert.Equal(ErrorType.NotFound, (await World.As(World.RegistrarA, permissions: new HashSet<string>([Permissions.Signing.Use])).SendAsync(new DeleteSignedFileCommand(id))).Failure());
        Assert.True((await World.As(World.ToolUser).SendAsync(new DeleteSignedFileCommand(id))).IsSuccess);

        Assert.Empty(World.Files.Stored);
        Assert.Equal(2, World.Files.Deleted.Count);
        Assert.Contains(World.Audit.Entries, e => e.Action == AuditActions.SignedFileDeleted && e.EntityId == id.ToString());
        Assert.Equal(0L, (await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().UsedBytes);
    }

    [Fact]
    public async Task Only_users_of_the_signing_tool_keep_signed_files_and_wrong_parameters_are_refused()
    {
        Assert.Equal(ErrorType.Forbidden, (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, World.ReaderA, ("a.txt", "a"))).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, "<script>", ("a.txt", "a"))).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync((SignatureFormat)42, SignaturePackaging.Detached, null, ("a.txt", "a"))).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null)).Failure());
        Assert.Empty(World.Files.Stored);
    }

    /// <summary>
    /// Saves a signature of files as the user of the signing tool.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="packaging">The packaging.</param>
    /// <param name="level">The level.</param>
    /// <param name="files">The signed files (name and text).</param>
    /// <returns>The result.</returns>
    private Task<Result<Guid>> SaveAsync(SignatureFormat format, SignaturePackaging packaging, string? level, params (string Name, string Text)[] files)
        => SaveAsync(format, packaging, level, World.ToolUser, files);

    /// <summary>
    /// Saves a signature of files as a user.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="packaging">The packaging.</param>
    /// <param name="level">The level.</param>
    /// <param name="user">The user.</param>
    /// <param name="files">The signed files (name and text).</param>
    /// <returns>The result.</returns>
    private Task<Result<Guid>> SaveAsync(SignatureFormat format, SignaturePackaging packaging, string? level, User user, params (string Name, string Text)[] files)
    {
        var signature = DocumentWorld.ScriptedSignatureVerifier.File("S1");
        var uploads = files.Select(static f => Upload(f.Name, f.Text)).ToList();
        return World.As(user).SendAsync(new SaveSignedFileCommand(
            format,
            packaging,
            level,
            new FileUpload(new MemoryStream(signature), "signature.p7s", "application/octet-stream", signature.Length),
            uploads));
    }
}
