using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Modules.Documents.PublicApi;
using ODC.Modules.Documents.Signing.Commands.DeleteSignedFile;
using ODC.Modules.Documents.Signing.Commands.SaveSignedFile;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.EventHandlers;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Modules.Documents.Signing.Queries.DownloadSignedFile;
using ODC.Modules.Documents.Signing.Queries.GetSignedFileLimits;
using ODC.Modules.Documents.Signing.Queries.ListSignedFiles;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Organizations.Contracts.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The files signed with the file signing tool: kept for their signer only when the server verified the signature,
/// within quotas no parallel saves can pass, in a bounded lane, audited, counted, seen by nobody else and deleted some
/// time after their owner left the organization.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class SignedFileTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_signature_holding_its_file_is_verified_kept_alone_listed_audited_and_counted()
    {
        var id = (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Enveloped, "XL-CSK", ("C:\\Users\\me\\contract.pdf", "%PDF contract"))).Ok();

        var list = (await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok();
        var file = Assert.Single(list.Files.Items);
        Assert.Equal(id, file.Id);
        Assert.Equal("contract.pdf", file.Title);
        Assert.Equal("contract.pdf.p7s", file.SignatureFileName);
        Assert.Equal("XL-CSK", file.Level);
        Assert.Equal(SignatureCheck.Server, file.Check);
        Assert.Null(file.Unverified);
        Assert.Equal("Підписант S1", file.SignerName);
        Assert.Equal(DocumentWorld.Start, file.SignedAt);
        Assert.Empty(file.Originals);
        Assert.Equal(file.TotalSize, list.UsedBytes);
        Assert.Equal(World.Signing.SignedFiles.PersonQuota(), list.QuotaBytes);

        // The server checked the uploaded file itself, as the person who signed it, behind the signatures of documents.
        Assert.Equal("%PDF contract", Encoding.UTF8.GetString(World.Verifier.Last!.Document.Span));
        Assert.Equal(World.ToolUser.TaxNumber, World.Verifier.Last.TaxNumber);
        Assert.Equal(NationalSignaturePriority.Low, World.Verifier.Last.Priority);
        Assert.Null(World.Verifier.Last.Files);
        Assert.Single(World.Files.In("signed"));
        Assert.Empty(World.Db.SignedFileReservations);

        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.FilesSigned);
        Assert.Equal(id.ToString(), entry.EntityId);
        Assert.Equal("Файлів: 1; CAdES XL-CSK, Server", entry.Details);

        var counts = await World.As(World.ToolUser).Get<DocumentFacts>().CountAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, Assert.Single(counts, static c => c.Kind == ContentKind.SignedFiles).Count);
        Assert.Equal(1, (await DashboardAsync()).FilesSignedThisMonth);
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
    public async Task The_list_is_sorted_by_name_size_or_date_and_cut_into_pages()
    {
        await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("b.txt", "a rather long content"));
        World.Clock.Now += TimeSpan.FromMinutes(1);
        await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("c.txt", "c"));
        World.Clock.Now += TimeSpan.FromMinutes(1);
        await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "two"));

        Assert.Equal(["a.txt", "c.txt", "b.txt"], await TitlesAsync(new ListSignedFilesQuery()));
        Assert.Equal(["a.txt", "b.txt", "c.txt"], await TitlesAsync(new ListSignedFilesQuery { SortBy = "title" }));
        Assert.Equal(["b.txt", "a.txt", "c.txt"], await TitlesAsync(new ListSignedFilesQuery { SortBy = "size", Descending = true }));
        Assert.Equal(["b.txt", "c.txt", "a.txt"], await TitlesAsync(new ListSignedFilesQuery { SortBy = "created" }));
        Assert.Equal(["a.txt", "c.txt", "b.txt"], await TitlesAsync(new ListSignedFilesQuery { SortBy = "unknown" }));
        Assert.Equal(["c.txt"], await TitlesAsync(new ListSignedFilesQuery { SortBy = "title", Page = 2, PageSize = 2 }));
    }

    [Fact]
    public async Task The_list_is_sorted_by_the_format_as_it_is_named_and_by_the_check()
    {
        await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("c.txt", "one"));
        World.Clock.Now += TimeSpan.FromMinutes(1);
        await SaveAsync(SignatureFormat.XAdES, SignaturePackaging.Detached, "B-LTA", ("a.txt", "two"));
        World.Clock.Now += TimeSpan.FromMinutes(1);
        await SaveAsync(SignatureFormat.AsicE, SignaturePackaging.Detached, "B-B", ("b.txt", "three"));

        Assert.Equal(["b.txt", "c.txt", "a.txt"], await TitlesAsync(new ListSignedFilesQuery { SortBy = "format" }));
        Assert.Equal(["a.txt", "c.txt", "b.txt"], await TitlesAsync(new ListSignedFilesQuery { SortBy = "format", Descending = true }));

        // One an earlier version kept without a verification comes after the verified ones.
        await World.Db.SignedFiles.Where(f => f.Title == "c.txt")
            .ExecuteUpdateAsync(static s => s.SetProperty(static f => f.Check, (SignatureCheck?)null), TestContext.Current.CancellationToken);
        Assert.Equal("c.txt", (await TitlesAsync(new ListSignedFilesQuery { SortBy = "check" }))[^1]);
        Assert.Equal("c.txt", (await TitlesAsync(new ListSignedFilesQuery { SortBy = "check", Descending = true }))[0]);
    }

    [Fact]
    public async Task A_signature_the_server_cannot_accept_as_the_signers_is_refused_and_nothing_is_kept()
    {
        World.Verifier.Refusal = Error.Validation("Сертифікат видано іншій особі.", "certificate_other_person");

        var result = await SaveAsync(SignatureFormat.PAdES, SignaturePackaging.Enveloped, null, ("order.pdf", "%PDF order"));

        Assert.Equal("certificate_other_person", result.Error?.Code);
        Assert.Empty((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().Files.Items);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Audit.Entries);
        Assert.Empty(World.Db.SignedFileReservations);
    }

    [Fact]
    public async Task A_signer_without_a_taxpayer_number_keeps_nothing()
    {
        var user = World.World.Master.Users.Single(u => u.Id == World.ToolUser.Id);
        user.SetTaxNumber(null);
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Enveloped, null, ("order.pdf", "%PDF order"));

        Assert.Equal("tax_number_required", result.Error?.Code);
        Assert.Null(World.Verifier.Last);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Audit.Entries);
        Assert.Empty(World.Db.SignedFileReservations);
    }

    [Fact]
    public async Task A_signer_whose_number_is_unconfirmed_keeps_nothing_and_their_number_stays_unconfirmed()
    {
        // Review R7-W04: the tool keeps a copy only under a number its owner confirmed by signing the cabinet's
        // statement; the signature is not even read, and keeping nothing confirms nothing either.
        World.SetTaxNumber(World.ToolUser, World.ToolUser.TaxNumber, confirmed: false);

        var result = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Enveloped, null, ("order.pdf", "%PDF order"));

        Assert.Equal(SignerTaxNumbers.UnconfirmedCode, result.Error?.Code);
        Assert.Null(World.Verifier.Last);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Audit.Entries);
        Assert.Empty(World.Db.SignedFileReservations);
        Assert.Empty(World.Db.Set<SignedFile>().AsNoTracking());
        Assert.Null(World.World.Master.Users.AsNoTracking().Single(u => u.Id == World.ToolUser.Id).TaxNumberConfirmedAt);
    }

    [Fact]
    public void The_index_of_the_quotas_carries_the_sizes_it_sums()
    {
        // Review R4-Q07: the sums of a person's quota are read from the index alone (an index-only scan), not from
        // every row of their files. (The runtime model drops what only the migrations read, the included columns
        // among them: the design-time model is the one the migrations are made from.)
        var model = World.Db.GetService<IDesignTimeModel>().Model;
        var index = model.FindEntityType(typeof(SignedFile))!.GetIndexes()
            .Single(static i => i.Properties.Select(static p => p.Name).SequenceEqual([nameof(SignedFile.OwnerId), nameof(SignedFile.CreatedAt)]));
        Assert.Equal([nameof(SignedFile.TotalSize)], index.GetIncludeProperties());
    }

    [Fact]
    public async Task An_upload_that_is_no_signature_of_its_file_is_refused_and_leaves_nothing_behind()
    {
        World.Verifier.Refusal = Error.Validation("Підпис не відповідає документу.", "signature_document_mismatch");

        var result = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"));

        Assert.Equal("signature_document_mismatch", result.Error?.Code);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Audit.Entries);
        Assert.Empty(World.Db.SignedFileReservations);
    }

    [Fact]
    public async Task A_pdf_whose_document_time_stamp_is_broken_or_of_an_unknown_authority_is_not_kept()
    {
        World.Verifier.Refusal = Error.Validation("Позначка часу документа пошкоджена або не відповідає файлу.", "signature_timestamp");
        var broken = await SaveAsync(SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-LTA", ("order.pdf", "%PDF order"));
        World.Verifier.Refusal = Error.Validation("Позначку часу документа видав надавач, якого немає в Довірчому списку.", "signature_timestamp_untrusted");
        var untrusted = await SaveAsync(SignatureFormat.PAdES, SignaturePackaging.Enveloped, "B-LTA", ("order.pdf", "%PDF order"));

        Assert.Equal("signature_timestamp", broken.Error?.Code);
        Assert.Equal("signature_timestamp_untrusted", untrusted.Error?.Code);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Db.SignedFileReservations);
    }

    [Fact]
    public async Task A_pdf_the_server_is_too_busy_to_check_is_not_kept()
    {
        World.Verifier.Refusal = new Error(DocumentSignatureVerifier.BusyCode, "Сервер зараз перевіряє багато PDF. Спробуйте ще раз за хвилину.", ErrorType.Unavailable);

        var result = await SaveAsync(SignatureFormat.PAdES, SignaturePackaging.Enveloped, null, ("order.pdf", "%PDF order"));

        Assert.Equal(ErrorType.Unavailable, result.Failure());
        Assert.Equal(DocumentSignatureVerifier.BusyCode, result.Error?.Code);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Audit.Entries);
    }

    [Fact]
    public async Task Several_files_outside_XAdES_and_ASiC_E_and_a_level_of_another_format_are_refused_before_anything_is_read()
    {
        var severalInCades = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"), ("b.txt", "bb"));
        var severalInAsicS = await SaveAsync(SignatureFormat.AsicS, SignaturePackaging.Enveloped, null, ("a.txt", "a"), ("b.txt", "bb"));
        var baselineCades = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, "B-B", ("a.txt", "a"));
        var cadesPades = await SaveAsync(SignatureFormat.PAdES, SignaturePackaging.Enveloped, "XL", ("order.pdf", "%PDF order"));

        Assert.Equal("signed_file_format", severalInCades.Error?.Code);
        Assert.Equal("signed_file_format", severalInAsicS.Error?.Code);
        Assert.Equal(ErrorType.Validation, baselineCades.Failure());
        Assert.Equal(ErrorType.Validation, cadesPades.Failure());
        Assert.Null(World.Verifier.Last);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Db.SignedFileReservations);
    }

    [Fact]
    public async Task A_detached_XAdES_signature_of_several_files_is_verified_against_each_by_name_and_keeps_them()
    {
        var id = (await SaveAsync(SignatureFormat.XAdES, SignaturePackaging.Detached, "B-LTA", ("C:\\docs\\a.txt", "a"), ("b.txt", "bb"))).Ok();

        // The verifier got every file with the name the signature's references use.
        Assert.Equal(["a", "bb"], World.Verifier.Last!.Files!.Select(static f => Encoding.UTF8.GetString(f.Span)));
        Assert.Equal(["a.txt", "b.txt"], World.Verifier.Last.FileNames);

        var file = Assert.Single((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().Files.Items);
        Assert.Equal(id, file.Id);
        Assert.Equal("a.txt.xml", file.SignatureFileName);
        Assert.Equal("B-LTA", file.Level);
        Assert.Equal(["a.txt", "b.txt"], file.Originals.Select(static o => o.FileName));
        Assert.Equal(3, World.Files.In("signed").Count);
    }

    [Fact]
    public async Task An_enveloped_XAdES_signature_holds_its_file_and_keeps_no_copy()
    {
        await SaveAsync(SignatureFormat.XAdES, SignaturePackaging.Enveloped, "B-B", ("act.txt", "act"));

        Assert.Null(World.Verifier.Last!.Files);
        Assert.Equal(["act.txt"], World.Verifier.Last.FileNames);
        var file = Assert.Single((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().Files.Items);
        Assert.Equal(SignatureFormat.XAdES, file.Format);
        Assert.Empty(file.Originals);
        Assert.Single(World.Files.In("signed"));
    }

    [Fact]
    public async Task A_container_of_several_files_is_verified_against_every_file_and_kept_without_copies()
    {
        await SaveAsync(SignatureFormat.AsicE, SignaturePackaging.Detached, "B-B", ("a.txt", "a"), ("b.txt", "bb"));

        // The verifier got every file, to match the container's manifest.
        Assert.Equal(["a", "bb"], World.Verifier.Last!.Files!.Select(static f => Encoding.UTF8.GetString(f.Span)));

        var file = Assert.Single((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery { Search = "B.TXT" })).Ok().Files.Items);
        Assert.Equal("a.txt, b.txt", file.Title);
        Assert.Equal(2, file.FileCount);
        Assert.Equal(SignatureCheck.Server, file.Check);
        Assert.Empty(file.Originals);
        Assert.Single(World.Files.In("signed"));
        Assert.Empty((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery { Search = "nothing" })).Ok().Files.Items);
    }

    [Fact]
    public async Task The_quota_of_a_person_refuses_what_does_not_fit_and_the_limits_of_one_upload_hold()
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

        // The signature may be larger than its files by the settings' margin only.
        var signature = new FileUpload(new MemoryStream(DocumentWorld.ScriptedSignatureVerifier.File("S1")), "s.p7s", "application/octet-stream", World.Signing.SignedFiles.MaxSignature() + 1);
        var tooLarge = await World.As(World.ToolUser).SendAsync(new SaveSignedFileCommand(SignatureFormat.CAdES, SignaturePackaging.Enveloped, null, signature, [Upload("a.txt", "a")]));
        Assert.Equal(ErrorType.Validation, tooLarge.Failure());
        Assert.Empty(World.Db.SignedFileReservations);
    }

    [Fact]
    public async Task Parallel_saves_cannot_pass_the_quota_together()
    {
        World.Signing.SignedFiles.PersonQuotaMegabytes = 1;
        var half = new string('x', 600 * 1024);
        using var verifying = new SemaphoreSlim(0);
        using var resume = new SemaphoreSlim(0);

        // The first save holds its reservation while it is being verified; the second one comes meanwhile.
        World.Verifier.During = _ =>
        {
            verifying.Release();
            resume.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        };
        _ = World.As(World.ToolUser);
        var first = Task.Run(() => SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("one.txt", half)), TestContext.Current.CancellationToken);
        Assert.True(await verifying.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        World.Verifier.During = null;

        await using var other = World.OpenContext();
        var second = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, World.ToolUser, other, ("two.txt", half));
        resume.Release();

        Assert.Equal("signed_files_quota", second.Error?.Code);
        Assert.True((await first).IsSuccess);
        Assert.Single((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().Files.Items);
        Assert.Empty(World.Db.SignedFileReservations);
    }

    [Fact]
    public async Task Many_saves_under_way_at_once_never_keep_more_than_the_quota()
    {
        // Review R7-Q02: eight whole saves (through the pipeline, each on a context and connection of its own) are under
        // way together — every one that got its space is held inside its verification while the next ones come — so
        // each quota decision is taken while the others are in flight. Three of 300 KB fit into a megabyte: exactly
        // three keep their files, the others are refused before anything is read, and what is kept stays within it.
        World.Signing.SignedFiles.PersonQuotaMegabytes = 1;
        World.Signing.SignedFiles.ConcurrentChecks = 8;
        World.Signing.SignedFiles.CheckWaitSeconds = 30;
        var cancellationToken = TestContext.Current.CancellationToken;
        var file = new string('x', 300 * 1024);
        using var resume = new SemaphoreSlim(0);
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        World.Verifier.During = _ =>
        {
            Volatile.Read(ref arrived).TrySetResult();
            resume.Wait(TimeSpan.FromSeconds(60), cancellationToken);
        };
        _ = World.As(World.ToolUser);
        var contexts = new List<OrganizationDbContext>();
        var held = new List<Task<Result<Guid>>>();
        var refused = 0;
        try
        {
            for (var i = 0; i < 8; i++)
            {
                var db = World.OpenContext();
                contexts.Add(db);
                var name = $"file-{i}.txt";
                Volatile.Write(ref arrived, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
                var save = Task.Run(() => SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, World.ToolUser, db, (name, file)), cancellationToken);
                var first = await Task.WhenAny(Volatile.Read(ref arrived).Task, save).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
                if (first == save)
                {
                    Assert.Equal("signed_files_quota", (await save).Error?.Code);
                    refused++;
                }
                else
                {
                    held.Add(save);
                }
            }

            Assert.Equal(3, held.Count);
            Assert.Equal(5, refused);

            // The held saves finish one after another (the fakes of the world are not shared between threads).
            while (held.Count > 0)
            {
                resume.Release();
                var done = await Task.WhenAny(held).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
                held.Remove(done);
                Assert.True((await done).IsSuccess);
            }
        }
        finally
        {
            World.Verifier.During = null;
            resume.Release(8);
            foreach (var db in contexts)
            {
                await db.DisposeAsync();
            }
        }

        var list = (await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok();
        Assert.Equal(3, list.Files.Items.Count);
        Assert.True(list.UsedBytes <= World.Signing.SignedFiles.PersonQuota(), $"{list.UsedBytes} bytes kept against a quota of {World.Signing.SignedFiles.PersonQuota()}.");
        Assert.Empty(await World.Db.SignedFileReservations.AsNoTracking().ToListAsync(cancellationToken));
        Assert.Equal("signed_files_quota", (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("late.txt", file))).Error?.Code);
    }

    [Fact]
    public async Task Reservations_made_at_the_same_moment_never_hold_more_than_the_quota_of_a_person()
    {
        World.Signing.SignedFiles.PersonQuotaMegabytes = 1;
        const long size = 300 * 1024;

        var outcomes = await ReserveTogetherAsync(Enumerable.Repeat(World.ToolUser.Id, 10), size);

        // Three fit into a megabyte and a fourth does not: exactly three of the ten, whichever came first.
        Assert.Equal(3, outcomes.Count(static o => o.IsSuccess));
        Assert.All(outcomes.Where(static o => !o.IsSuccess), static o => Assert.Equal("signed_files_quota", o.Error?.Code));
        var held = await World.Db.SignedFileReservations.AsNoTracking().Where(r => r.OwnerId == World.ToolUser.Id).SumAsync(static r => r.Size, TestContext.Current.CancellationToken);
        Assert.Equal(3 * size, held);
        Assert.True(held <= World.Signing.SignedFiles.PersonQuota(), $"{held} bytes held against a quota of {World.Signing.SignedFiles.PersonQuota()}.");
    }

    [Fact]
    public async Task Reservations_of_several_people_at_the_same_moment_never_hold_more_than_the_quota_of_the_organization()
    {
        World.Signing.SignedFiles.PersonQuotaMegabytes = 1;
        World.Signing.SignedFiles.OrganizationQuotaMegabytes = 1;
        const long size = 300 * 1024;
        Guid[] people = [World.ToolUser.Id, World.RegistrarA.Id, World.AuthorA.Id, World.SignerA.Id];

        // Two saves of each person: alone, every person's two would fit into their own quota.
        var outcomes = await ReserveTogetherAsync(people.SelectMany(static p => new[] { p, p }), size);

        Assert.Equal(3, outcomes.Count(static o => o.IsSuccess));
        Assert.All(outcomes.Where(static o => !o.IsSuccess), static o => Assert.Equal("signed_files_quota", o.Error?.Code));
        Assert.Contains(outcomes, static o => o.Error?.Message.Contains("організації", StringComparison.Ordinal) == true);
        var reservations = await World.Db.SignedFileReservations.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(3 * size, reservations.Sum(static r => r.Size));
        Assert.True(reservations.Sum(static r => r.Size) <= World.Signing.SignedFiles.OrganizationQuota());
        Assert.All(reservations.GroupBy(static r => r.OwnerId), g => Assert.True(g.Sum(static r => r.Size) <= World.Signing.SignedFiles.PersonQuota()));
    }

    [Fact]
    public async Task A_reservation_counts_against_both_quotas_until_it_expires()
    {
        World.Signing.SignedFiles.PersonQuotaMegabytes = 1;
        World.Signing.SignedFiles.OrganizationQuotaMegabytes = 1;
        var half = new string('x', 600 * 1024);

        // A save of another person under way fills the organization's space.
        World.Db.SignedFileReservations.Add(new SignedFileReservation(World.RegistrarA.Id, 600 * 1024, DocumentWorld.Start + TimeSpan.FromMinutes(30)));

        // A save of the person's own that crashed an hour ago holds nothing any more.
        World.Db.SignedFileReservations.Add(new SignedFileReservation(World.ToolUser.Id, 900 * 1024, DocumentWorld.Start - TimeSpan.FromMinutes(1)));
        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var refused = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("one.txt", half));
        Assert.Equal("signed_files_quota", refused.Error?.Code);
        Assert.Contains("організації", refused.Error?.Message, StringComparison.Ordinal);

        World.Clock.Now += TimeSpan.FromMinutes(31);
        Assert.True((await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("one.txt", half))).IsSuccess);
        Assert.Empty(await World.Db.SignedFileReservations.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));

        var limits = (await World.As(World.ToolUser).SendAsync(new GetSignedFileLimitsQuery())).Ok();
        Assert.Equal((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().UsedBytes, limits.UsedBytes);
        Assert.Equal(World.Signing.SignedFiles.PersonQuota(), limits.QuotaBytes);
        Assert.Equal(World.Signing.SignedFiles.MaxFiles(), limits.MaxFilesBytes);
        Assert.Equal(World.Signing.SignedFiles.MaxSignature(), limits.MaxSignatureBytes);
        Assert.Equal(SignedFile.MaxOriginals, limits.MaxFiles);
    }

    [Fact]
    public async Task A_save_that_gets_no_turn_of_the_lane_is_refused_for_now_and_gives_its_space_back()
    {
        World.Signing.SignedFiles.ConcurrentChecks = 1;
        World.Signing.SignedFiles.CheckWaitSeconds = 1;
        var checks = World.As(World.ToolUser).Get<SignedFileChecks>();

        using (var turn = await checks.EnterAsync(TestContext.Current.CancellationToken))
        {
            Assert.NotNull(turn);
            var busy = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"));
            Assert.Equal(ErrorType.Unavailable, busy.Failure());
            Assert.Equal("signing_busy", busy.Error?.Code);
            Assert.Null(World.Verifier.Last);
            Assert.Empty(World.Db.SignedFileReservations);
        }

        Assert.True((await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"))).IsSuccess);
        Assert.Equal(1, checks.Free);
    }

    [Fact]
    public async Task A_save_whose_request_is_cut_off_or_fails_after_the_commit_keeps_the_row_with_its_files()
    {
        // Review R3-C04: the request was cancelled, or its connection failed, once the row was committed: the save looked
        // failed, its files were deleted and the row stayed without them.
        using var cut = new CancellationTokenSource();
        await using var cancelled = World.OpenContext(new SaveHook(after: token =>
        {
            cut.Cancel();
            token.ThrowIfCancellationRequested();
        }));
        await using var broken = World.OpenContext(new SaveHook(after: static _ => throw new IOException("The connection is gone.")));

        var first = await World.As(World.ToolUser, cancelled).Get<IRequestHandler<SaveSignedFileCommand, Result<Guid>>>()
            .HandleAsync(Command(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a")), cut.Token);
        var second = await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, World.ToolUser, broken, ("b.txt", "b"));

        Assert.True(cut.IsCancellationRequested);
        var rows = await World.Db.SignedFiles.AsNoTracking().Include(static f => f.Originals).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new[] { first.Ok(), second.Ok() }.Order(), rows.Select(static r => r.Id).Order());
        Assert.Equal(World.Files.Stored.Keys.Order(StringComparer.Ordinal), rows.SelectMany(static r => r.StorageKeys()).Order(StringComparer.Ordinal));
        Assert.Equal(4, World.Files.Stored.Count);
        Assert.Empty(World.Files.Deleted);
        Assert.Equal(2, World.Audit.Entries.Count(static e => e.Action == AuditActions.FilesSigned));
        Assert.Empty(World.Db.SignedFileReservations.AsNoTracking());
    }

    [Fact]
    public async Task A_save_cut_off_or_failed_before_the_commit_keeps_nothing()
    {
        // Review R3-C04. The request is cut off while its signature is checked; then the save itself fails, and the disk refuses
        // to delete one of the files: the others go, the space is given back and the failure of the save is what is told.
        using var cut = new CancellationTokenSource();
        World.Verifier.During = _ => cut.Cancel();
        await using var other = World.OpenContext();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => World.As(World.ToolUser, other).Get<IRequestHandler<SaveSignedFileCommand, Result<Guid>>>()
            .HandleAsync(Command(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a")), cut.Token));
        World.Verifier.During = null;
        await NothingIsKeptAsync();
        Assert.Empty(World.Files.Stored);

        string? stuck = null;
        World.Files.RefusesToDelete = key => (stuck ??= key) == key;
        await using var failing = World.OpenContext(new SaveHook(before: static () => throw new TimeoutException("The database is busy.")));
        await Assert.ThrowsAsync<TimeoutException>(() => SaveAsync(SignatureFormat.XAdES, SignaturePackaging.Detached, null, World.ToolUser, failing, ("a.txt", "a"), ("b.txt", "b")));
        await NothingIsKeptAsync();
        Assert.Equal(stuck, Assert.Single(World.Files.Stored).Key);
        Assert.Equal(2, World.Files.Deleted.Count);

        // The same space is free again and the next save is kept.
        World.Files.RefusesToDelete = null;
        Assert.True((await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"))).IsSuccess);
    }

    [Fact]
    public async Task A_file_the_disk_refuses_to_delete_stops_neither_the_deletion_nor_the_other_files()
    {
        var id = (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"))).Ok();
        string? stuck = null;
        World.Files.RefusesToDelete = key => (stuck ??= key) == key;

        Assert.True((await World.As(World.ToolUser).SendAsync(new DeleteSignedFileCommand(id))).IsSuccess);

        Assert.Equal(stuck, Assert.Single(World.Files.Stored).Key);
        Assert.Single(World.Files.Deleted);
        Assert.Empty(await World.Db.SignedFiles.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_files_of_a_person_who_left_are_deleted_after_the_retention_and_audited()
    {
        World.Signing.SignedFiles.RetentionDaysAfterDeparture = 30;
        var id = (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"))).Ok();
        await LeaveAsync(World.ToolUser);

        var retention = World.As(World.ToolUser).Get<SignedFileRetention>();
        World.Clock.Now += TimeSpan.FromDays(29);
        Assert.Equal(0, await retention.SweepAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, World.Files.Stored.Count);

        World.Clock.Now += TimeSpan.FromDays(2);
        Assert.Equal(1, await retention.SweepAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await World.Db.SignedFiles.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Empty(World.Files.Stored);
        Assert.Equal(2, World.Files.Deleted.Count);
        var expired = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.SignedFileExpired);
        Assert.Equal(id.ToString(), expired.EntityId);
        Assert.Equal("Файлів: 1; CAdES", expired.Details);

        // No entry about the signing tool's files names a file (review R4-T04): the names are masked content.
        Assert.All(
            World.Audit.Entries.Where(static e => e.Action is AuditActions.FilesSigned or AuditActions.SignedFileExpired or AuditActions.SignedFileDeleted),
            static e => Assert.DoesNotContain("a.txt", e.Details ?? string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_files_of_a_person_who_comes_back_are_kept()
    {
        World.Signing.SignedFiles.RetentionDaysAfterDeparture = 1;
        await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"));
        var positions = await World.Db.StaffPositions.AsNoTracking().Where(p => p.UserId == World.ToolUser.Id).ToListAsync(TestContext.Current.CancellationToken);
        await LeaveAsync(World.ToolUser);
        Assert.NotNull((await World.Db.SignedFiles.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken)).RemoveAfter);

        // A departure delivered again changes nothing; a position again keeps the files.
        await LeaveAsync(World.ToolUser);
        foreach (var position in positions)
        {
            World.Db.StaffPositions.Add(new StaffPosition(position.UserId, position.OrganizationUnitId, position.RoleId, position.Title, position.IsPrimary));
        }

        await World.Db.SaveChangesAsync(TestContext.Current.CancellationToken);
        World.Clock.Now += TimeSpan.FromDays(2);
        Assert.Equal(0, await World.As(World.ToolUser).Get<SignedFileRetention>().SweepAsync(TestContext.Current.CancellationToken));
        Assert.Null((await World.Db.SignedFiles.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken)).RemoveAfter);
        Assert.Equal(2, World.Files.Stored.Count);
    }

    [Fact]
    public async Task A_signature_an_earlier_version_kept_unverified_is_listed_but_not_counted()
    {
        await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, ("a.txt", "a"));
        await World.Db.SignedFiles.ExecuteUpdateAsync(static s => s.SetProperty(static f => f.Check, (SignatureCheck?)null), TestContext.Current.CancellationToken);

        Assert.Single((await World.As(World.ToolUser).SendAsync(new ListSignedFilesQuery())).Ok().Files.Items);
        var counts = await World.As(World.ToolUser).Get<DocumentFacts>().CountAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, Assert.Single(counts, static c => c.Kind == ContentKind.SignedFiles).Count);
        Assert.Equal(0, (await DashboardAsync()).FilesSignedThisMonth);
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
        Assert.Equal(ErrorType.Forbidden, (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null, World.ReaderA, null, ("a.txt", "a"))).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, "<script>", ("a.txt", "a"))).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync((SignatureFormat)42, SignaturePackaging.Detached, null, ("a.txt", "a"))).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(SignatureFormat.CAdES, SignaturePackaging.Detached, null)).Failure());
        Assert.Empty(World.Files.Stored);
    }

    /// <summary>
    /// The command that keeps a signature of files.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="packaging">The packaging.</param>
    /// <param name="level">The level.</param>
    /// <param name="files">The signed files (name and text).</param>
    /// <returns>The command.</returns>
    private static SaveSignedFileCommand Command(SignatureFormat format, SignaturePackaging packaging, string? level, params (string Name, string Text)[] files)
    {
        var signature = DocumentWorld.ScriptedSignatureVerifier.File("S1");
        return new SaveSignedFileCommand(
            format,
            packaging,
            level,
            new FileUpload(new MemoryStream(signature), "signature.p7s", "application/octet-stream", signature.Length),
            files.Select(static f => Upload(f.Name, f.Text)).ToList());
    }

    /// <summary>
    /// Asserts that no signed file, reservation or audit entry of one is kept.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task NothingIsKeptAsync()
    {
        Assert.Empty(await World.Db.SignedFiles.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Empty(await World.Db.SignedFileReservations.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Action == AuditActions.FilesSigned);
    }

    /// <summary>
    /// Reads the home page of the user of the signing tool, who also views documents.
    /// </summary>
    /// <returns>The figures.</returns>
    private Task<DashboardSummaryDto> DashboardAsync()
        => World.As(World.ToolUser, permissions: new HashSet<string>([Permissions.Signing.Use, Permissions.Documents.View])).SendAsync(new GetDashboardQuery());

    /// <summary>
    /// Lists the signed files of the tool's user.
    /// </summary>
    /// <param name="query">The page and the order.</param>
    /// <returns>The titles of the page.</returns>
    private async Task<IReadOnlyList<string>> TitlesAsync(ListSignedFilesQuery query)
        => [.. (await World.As(World.ToolUser).SendAsync(query)).Ok().Files.Items.Select(static f => f.Title)];

    /// <summary>
    /// Takes every position of a person away and delivers their departure to the reactions of the module.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>A task.</returns>
    private async Task LeaveAsync(User user)
    {
        await World.Db.StaffPositions.Where(p => p.UserId == user.Id).ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        var reaction = World.As(user).Get<IEnumerable<IDomainEventHandler<LeftOrganization>>>().OfType<SignedFileOffboarding>().Single();
        await reaction.HandleAsync(new LeftOrganization(user.Id), TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Reserves space for every owner at the same moment: each reservation on a context and connection of its own, all
    /// of them opened first and then let go by one signal, so they meet in the database at once and only the lock of the
    /// quota orders them.
    /// </summary>
    /// <param name="owners">Who reserves, once per entry.</param>
    /// <param name="size">The bytes of each reservation.</param>
    /// <returns>The outcome of each reservation.</returns>
    private async Task<Result<SignedFileReservation>[]> ReserveTogetherAsync(IEnumerable<Guid> owners, long size)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var contexts = owners.Select(o => (Owner: o, Db: World.OpenContext())).ToList();
        try
        {
            foreach (var (_, db) in contexts)
            {
                await db.Database.OpenConnectionAsync(cancellationToken);
            }

            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var reservations = contexts
                .Select(c => Task.Run(
                    async () =>
                    {
                        await start.Task;
                        return await new SignedFileQuota(c.Db, Options.Create(World.Signing), World.Clock).ReserveAsync(c.Owner, size, cancellationToken);
                    },
                    cancellationToken))
                .ToList();
            start.SetResult();
            return await Task.WhenAll(reservations);
        }
        finally
        {
            foreach (var (_, db) in contexts)
            {
                await db.DisposeAsync();
            }
        }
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
        => SaveAsync(format, packaging, level, World.ToolUser, null, files);

    /// <summary>
    /// Saves a signature of files as a user.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="packaging">The packaging.</param>
    /// <param name="level">The level.</param>
    /// <param name="user">The user.</param>
    /// <param name="db">The database context of the request (the shared one by default).</param>
    /// <param name="files">The signed files (name and text).</param>
    /// <returns>The result.</returns>
    private Task<Result<Guid>> SaveAsync(SignatureFormat format, SignaturePackaging packaging, string? level, User user, OrganizationDbContext? db, params (string Name, string Text)[] files)
        => World.As(user, db).SendAsync(Command(format, packaging, level, files));

    /// <summary>
    /// Does something right before or after the save that keeps a signed file (after its commit).
    /// </summary>
    /// <param name="before">What to do before it.</param>
    /// <param name="after">What to do after it, with the token of the save.</param>
    private sealed class SaveHook(Action? before = null, Action<CancellationToken>? after = null) : SaveChangesInterceptor
    {
        /// <inheritdoc />
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (KeepsSignedFile(eventData))
            {
                before?.Invoke();
            }

            return ValueTask.FromResult(result);
        }

        /// <inheritdoc />
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (KeepsSignedFile(eventData))
            {
                after?.Invoke(cancellationToken);
            }

            return ValueTask.FromResult(result);
        }

        /// <summary>
        /// Whether the save is that of a signed file (not of its reservation).
        /// </summary>
        /// <param name="eventData">The event.</param>
        /// <returns>Whether it is.</returns>
        private static bool KeepsSignedFile(DbContextEventData eventData) => eventData.Context!.ChangeTracker.Entries<SignedFile>().Any();
    }
}
