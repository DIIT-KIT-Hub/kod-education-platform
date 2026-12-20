using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Commands.SigningTurn;
using ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;
using ODC.Modules.Documents.Signing.Commands.IssueTaxNumberChallenge;
using ODC.Modules.Documents.Signing.Controllers;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Queries.DownloadTaxNumberEvidence;
using ODC.Modules.Documents.Signing.Queries.ListTaxNumberEvidence;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Signatures;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// The binding of a taxpayer number to an account (review R2-V01): only a signature of the cabinet's own challenge — the
/// account, the number, a one-time code, signed as an enveloped CAdES with a key whose certificate carries the number —
/// confirms it; a document signature or a file of the signing tool never does, and neither signs under an unconfirmed
/// number. The signatures are real ones of a test certification authority, checked by the server's verifier.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class TaxNumberConfirmationTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The settings of a cabinet at a public address (its trailing slash is not part of the statement).
    /// </summary>
    private static readonly IOptions<EmailOptions> Site = Options.Create(new EmailOptions { SiteUrl = "https://cabinet.example.com/" });

    [Fact]
    public async Task A_signature_of_the_challenge_binds_the_number_to_the_account_and_is_audited()
    {
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);

        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        Assert.False(issued.Confirmed);
        Assert.Equal(DocumentWorld.Start + TaxNumberChallenges.Lifetime, issued.ExpiresAt);
        var data = Convert.FromBase64String(issued.Data!);
        var text = Encoding.UTF8.GetString(data);
        Assert.Contains(number, text, StringComparison.Ordinal);
        Assert.Contains(World.SignerA.Id.ToString(), text, StringComparison.Ordinal);

        // Reviews R2-W02, R3-W06, R6-W01: the statement names the cabinet by its name and public address and the account
        // by its e-mail too, so the owner who reads it before signing knows what and where they confirm.
        Assert.Contains(TaxNumberChallenges.CabinetName, text, StringComparison.Ordinal);
        Assert.Contains("https://odc.test", text, StringComparison.Ordinal);
        Assert.Contains(World.SignerA.Email!, text, StringComparison.Ordinal);

        using var key = keys.Issue(number);
        var confirmed = await World.As(World.SignerA).SendAsync(new ConfirmTaxNumberCommand(issued.Challenge!, Sign(data, key, World.Clock.Now.AddMinutes(-1))));

        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);
        Assert.True(World.Verifier.Last!.Enveloped);
        Assert.Equal(number, World.Verifier.Last.TaxNumber);
        Assert.Equal(World.Clock.Now, ConfirmedAt(World.SignerA));
        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.TaxNumberConfirmed);
        Assert.Equal(World.SignerA.Id.ToString(), entry.EntityId);
        Assert.DoesNotContain(number, entry.Details ?? string.Empty, StringComparison.Ordinal);

        // Bound: no further challenge, and the person signs documents.
        var again = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        Assert.True(again.Confirmed);
        Assert.Null(again.Challenge);
        Assert.Null(again.Data);
        keys.Detach();
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);
        (await SignAsync(World.SignerA, id)).Ok();
    }

    [Fact]
    public async Task A_confirmation_keeps_the_signed_statement_and_tells_the_other_holders_without_naming_anyone()
    {
        // Review R2-W02: the statement and the signature are kept as the evidence of the binding, and every other account
        // that holds the number unconfirmed is told it can no longer sign under it — not who confirmed it, nor the number;
        // review R2-Y02: only at an address its owner proved, and the audit entry names who was told.
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        World.SetTaxNumber(World.SignerA2, number, confirmed: false);
        World.SetTaxNumber(World.AuthorA, number, confirmed: false);
        var proved = World.World.Master.Users.Single(u => u.Id == World.SignerA2.Id);
        proved.EmailConfirmed = true;
        World.World.Master.SaveChanges();

        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        var data = Convert.FromBase64String(issued.Data!);
        using var key = keys.Issue(number);
        var signature = Sign(data, key, World.Clock.Now.AddMinutes(-1));
        var confirmed = await ConfirmAsync(issued, signature);
        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);

        var evidence = Assert.Single(World.World.Master.Set<TaxNumberConfirmation>().AsNoTracking().ToList());
        Assert.Equal(World.SignerA.Id, evidence.UserId);
        Assert.Equal(data, evidence.Statement);
        Assert.Equal(Convert.FromBase64String(signature), evidence.Signature);
        Assert.Equal(World.Clock.Now, evidence.ConfirmedAt);
        Assert.False(string.IsNullOrEmpty(evidence.CertificateIssuer));
        Assert.False(string.IsNullOrEmpty(evidence.CertificateSerialNumber));

        var told = World.World.Emails.Sent.OrderBy(static m => m.To, StringComparer.Ordinal).ToList();
        Assert.Equal([World.SignerA2.Email!], told.Select(static m => m.To));
        foreach (var message in told)
        {
            Assert.Equal(AccountEmails.TaxNumberConfirmedElsewhere(World.World.Master.Users.AsNoTracking().Single(u => u.Email == message.To), "https://odc.test/").Subject, message.Subject);
            foreach (var text in new[] { message.Html, message.Text, message.Subject, message.ToName })
            {
                Assert.DoesNotContain(number, text, StringComparison.Ordinal);
                Assert.DoesNotContain(World.SignerA.Email!, text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(World.SignerA.FullName, text, StringComparison.Ordinal);
            }
        }

        // The address its owner proved is greeted by name; one nobody proved is not told at all (it may be anyone's).
        Assert.Equal(proved.FullName, told.Single(m => m.To == World.SignerA2.Email).ToName);
        Assert.DoesNotContain(told, m => m.To == World.AuthorA.Email);

        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.TaxNumberConfirmed);
        Assert.EndsWith($"інших облікових записів із цим номером: 2; повідомлено (1): {World.SignerA2.Id}", entry.Details, StringComparison.Ordinal);
        Assert.DoesNotContain(number, entry.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_confirmation_tells_at_most_ten_other_holders_and_counts_the_rest()
    {
        // Review R2-Y03: a mass import that typed one number into many accounts must not make the confirmation's save
        // unbounded; the platform administrator finds the rest by the number.
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        var holders = Enumerable.Range(0, SignerTaxNumbers.MaxNotices + 2)
            .Select(i =>
            {
                var email = $"holder{i}@example.com";
                var holder = new User(email, "Тримач", $"Номера{i}", null) { NormalizedEmail = email.ToUpperInvariant(), EmailConfirmed = true };
                holder.SetTaxNumber(number);
                return holder;
            })
            .ToList();
        World.World.Master.Users.AddRange(holders);
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        using var key = keys.Issue(number);
        var confirmed = await ConfirmAsync(issued, Sign(Convert.FromBase64String(issued.Data!), key, World.Clock.Now.AddMinutes(-1)));
        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);

        Assert.Equal(SignerTaxNumbers.MaxNotices, World.World.Emails.Sent.Count(static m => m.To.StartsWith("holder", StringComparison.Ordinal)));
        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.TaxNumberConfirmed);
        Assert.Contains($"інших облікових записів із цим номером: {SignerTaxNumbers.MaxNotices + 2}; повідомлено ({SignerTaxNumbers.MaxNotices}):", entry.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_challenge_is_issued_and_answered_only_for_an_address_its_owner_proved()
    {
        // Review R2-Y01: the statement names the account by its e-mail; an administrator who put another person's
        // address on a stooge account gets no statement naming it.
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        using var key = keys.Issue(number);
        var signature = Sign(Convert.FromBase64String(issued.Data!), key, World.Clock.Now.AddMinutes(-1));
        var stored = World.World.Master.Users.Single(u => u.Id == World.SignerA.Id);
        stored.EmailConfirmed = false;
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        var refused = await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand());
        Assert.Equal(SignerTaxNumbers.EmailUnconfirmedCode, refused.Error?.Code);
        Assert.Equal(ErrorType.Conflict, refused.Failure());
        Assert.Contains("підтвердьте свою електронну пошту", refused.Error!.Message, StringComparison.Ordinal);

        // A challenge issued before the address became unproven confirms nothing either.
        var answered = await ConfirmAsync(issued, signature);
        Assert.Equal(SignerTaxNumbers.EmailUnconfirmedCode, answered.Error?.Code);
        Assert.Null(World.Verifier.Last);
        Assert.Null(ConfirmedAt(World.SignerA));
    }

    [Fact]
    public async Task A_statement_binds_nothing_for_a_sign_in_that_was_ended_meanwhile()
    {
        // Review R1-A02: an administrator ended the sessions after the request was authenticated, and its statement still
        // bound the number to the account.
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        var stored = World.World.Master.Users.Single(u => u.Id == World.SignerA.Id);
        stored.SecurityStamp = "STAMP";
        var family = new RefreshTokenFamily(stored.Id, [1], "STAMP", "mfa", false, World.Clock.Now, World.Clock.Now.AddHours(1), null, null);
        World.World.Master.RefreshTokenFamilies.Add(family);
        await World.World.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        World.As(World.SignerA).Get<AccountSaves>().Authenticated(stored.Id, family.Id);
        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        using var key = keys.Issue(number);
        var signature = Sign(Convert.FromBase64String(issued.Data!), key, World.Clock.Now.AddMinutes(-1));
        await SetStampAsync("ADMINISTRATOR");

        await Assert.ThrowsAsync<SignInEndedException>(() => ConfirmAsync(issued, signature));

        Assert.Null(ConfirmedAt(World.SignerA));
        Assert.Empty(World.World.Master.Set<TaxNumberConfirmation>().AsNoTracking().ToList());
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Action == AuditActions.TaxNumberConfirmed);

        // While the sign-in stands the same statement binds it.
        await SetStampAsync("STAMP");
        var confirmed = await ConfirmAsync(issued, signature);
        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);
        Assert.Equal(World.Clock.Now, ConfirmedAt(World.SignerA));

        Task<int> SetStampAsync(string stamp)
            => World.World.Master.Users.Where(u => u.Id == World.SignerA.Id).ExecuteUpdateAsync(s => s.SetProperty(static u => u.SecurityStamp, stamp), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_statement_confirms_once()
    {
        // Review R2-W03: the code of the statement is one-time indeed — the same challenge and signature sent again
        // after an administrator took the number away and typed it again bind nothing a second time.
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        using var key = keys.Issue(number);
        var signature = Sign(Convert.FromBase64String(issued.Data!), key, World.Clock.Now.AddMinutes(-1));
        Assert.True((await ConfirmAsync(issued, signature)).IsSuccess);
        World.SetTaxNumber(World.SignerA, number, confirmed: false);

        var replayed = await ConfirmAsync(issued, signature);

        Assert.Equal(ConfirmTaxNumberHandler.ChallengeInvalidCode, replayed.Error?.Code);
        Assert.Null(ConfirmedAt(World.SignerA));
        var evidence = Assert.Single(World.World.Master.Set<TaxNumberConfirmation>().AsNoTracking().ToList());
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(issued.Data!)), evidence.StatementHash);
        Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.TaxNumberConfirmed);

        // A new challenge confirms it again.
        var again = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        Assert.True((await ConfirmAsync(again, Sign(Convert.FromBase64String(again.Data!), key, World.Clock.Now))).IsSuccess);
        Assert.Equal(2, World.World.Master.Set<TaxNumberConfirmation>().AsNoTracking().Count());
    }

    [Fact]
    public async Task The_statement_is_judged_at_its_receipt_whatever_time_the_signers_clock_wrote()
    {
        // Review R2-W03: the challenge's ten minutes bound when the statement was signed; a computer whose clock is hours
        // off writes a signing time the server neither needs nor refuses.
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        using var key = keys.Issue(number);

        var behind = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        var confirmed = await ConfirmAsync(behind, Sign(Convert.FromBase64String(behind.Data!), key, World.Clock.Now.AddHours(-5)));

        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);
        Assert.True(World.Verifier.Last!.AtReceipt);
        Assert.Equal(World.Clock.Now, ConfirmedAt(World.SignerA));

        World.SetTaxNumber(World.SignerA, number, confirmed: false);
        var ahead = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        Assert.True((await ConfirmAsync(ahead, Sign(Convert.FromBase64String(ahead.Data!), key, World.Clock.Now.AddHours(5)))).IsSuccess);
    }

    [Fact]
    public async Task A_save_of_the_account_loaded_before_the_confirmation_cannot_write_it_away()
    {
        // Review R2-W03: the confirmation gives the account a new concurrency stamp, so a save that loaded the account
        // before it (Identity's store writes every property) fails and is made again instead of clearing the number's
        // confirmation while its evidence, audit entry and notices stay.
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        await using var stale = new MasterDbContext((DbContextOptions<MasterDbContext>)World.World.Master.GetService<IDbContextOptions>());
        var loaded = await stale.Users.SingleAsync(u => u.Id == World.SignerA.Id, TestContext.Current.CancellationToken);

        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        using var key = keys.Issue(number);
        Assert.True((await ConfirmAsync(issued, Sign(Convert.FromBase64String(issued.Data!), key, World.Clock.Now.AddMinutes(-1)))).IsSuccess);

        loaded.UpdatePersonalData("Застаріла", loaded.FirstName, loaded.MiddleName, loaded.PhoneNumber);
        stale.Update(loaded);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.Equal(World.Clock.Now, ConfirmedAt(World.SignerA));
    }

    [Fact]
    public async Task A_platform_administrator_reads_the_signed_statements_and_the_reading_is_audited()
    {
        // Review R2-V03: whoever resolves who a number belongs to reads the statement the owner signed and downloads the
        // signature to have it checked again; nobody else may.
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        using var key = keys.Issue(number);
        var signature = Sign(Convert.FromBase64String(issued.Data!), key, World.Clock.Now.AddMinutes(-1));
        Assert.True((await ConfirmAsync(issued, signature)).IsSuccess);
        var platform = World.As(World.AuthorA, permissions: new HashSet<string>([Permissions.Administration.AllOrganizations]));

        var evidence = Assert.Single((await platform.SendAsync(new ListTaxNumberEvidenceQuery(World.SignerA.Id))).Ok());
        Assert.Equal(Encoding.UTF8.GetString(Convert.FromBase64String(issued.Data!)), evidence.Statement);
        Assert.Equal(World.Clock.Now, evidence.ConfirmedAt);
        Assert.False(string.IsNullOrEmpty(evidence.CertificateSerialNumber));
        var file = (await platform.SendAsync(new GetTaxNumberEvidenceSignatureQuery(World.SignerA.Id, evidence.Id))).Ok();
        using (var copy = new MemoryStream())
        {
            await file.Content.CopyToAsync(copy, TestContext.Current.CancellationToken);
            Assert.Equal(Convert.FromBase64String(signature), copy.ToArray());
        }

        Assert.Equal(2, World.Audit.Entries.Count(e => e.Action == AuditActions.TaxNumberEvidenceRead && e.EntityId == World.SignerA.Id.ToString()));
        Assert.Equal(ErrorType.NotFound, (await platform.SendAsync(new GetTaxNumberEvidenceSignatureQuery(World.SignerA2.Id, evidence.Id))).Failure());

        // An organization's administrator, let alone the owner, reads none of it.
        var organization = World.As(World.AuthorA, permissions: new HashSet<string>([Permissions.Users.View, Permissions.Users.Manage]));
        Assert.Equal(ErrorType.Forbidden, (await organization.SendAsync(new ListTaxNumberEvidenceQuery(World.SignerA.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await World.As(World.SignerA).SendAsync(new GetTaxNumberEvidenceSignatureQuery(World.SignerA.Id, evidence.Id))).Failure());
    }

    [Fact]
    public async Task A_confirmation_nobody_else_holds_the_number_of_tells_nobody()
    {
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);

        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        using var key = keys.Issue(number);
        var confirmed = await ConfirmAsync(issued, Sign(Convert.FromBase64String(issued.Data!), key, World.Clock.Now.AddMinutes(-1)));
        Assert.True(confirmed.IsSuccess, confirmed.Error?.Message);

        Assert.DoesNotContain(World.World.Emails.Sent, static m => m.Subject.Contains("РНОКПП", StringComparison.Ordinal));
        Assert.Single(World.World.Master.Set<TaxNumberConfirmation>().AsNoTracking().ToList());
        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.TaxNumberConfirmed);
        Assert.DoesNotContain("повідомлено", entry.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_challenge_holds_only_for_its_account_its_number_and_ten_minutes()
    {
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        using var key = keys.Issue(number);
        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        var signature = Sign(Convert.FromBase64String(issued.Data!), key, World.Clock.Now.AddMinutes(-1));

        // A changed token, another account's, garbage.
        var token = issued.Challenge!;
        var tampered = token[..^3] + (token[^3] == 'A' ? 'B' : 'A') + token[^2..];
        Assert.Equal(ConfirmTaxNumberHandler.ChallengeInvalidCode, (await World.As(World.SignerA).SendAsync(new ConfirmTaxNumberCommand(tampered, signature))).Error?.Code);
        Assert.Equal(ConfirmTaxNumberHandler.ChallengeInvalidCode, (await World.As(World.SignerA2).SendAsync(new ConfirmTaxNumberCommand(token, signature))).Error?.Code);
        Assert.Equal(ConfirmTaxNumberHandler.ChallengeInvalidCode, (await World.As(World.SignerA).SendAsync(new ConfirmTaxNumberCommand("not a token", signature))).Error?.Code);

        // Expired after ten minutes.
        World.Clock.Now += TaxNumberChallenges.Lifetime;
        Assert.Equal(ConfirmTaxNumberHandler.ChallengeInvalidCode, (await World.As(World.SignerA).SendAsync(new ConfirmTaxNumberCommand(token, signature))).Error?.Code);
        World.Clock.Now -= TaxNumberChallenges.Lifetime;

        // The number changed on the card since it was issued.
        World.SetTaxNumber(World.SignerA, "1234567899", confirmed: false);
        var stale = await World.As(World.SignerA).SendAsync(new ConfirmTaxNumberCommand(token, signature));
        Assert.Equal(ErrorType.Validation, stale.Failure());
        Assert.Equal(ConfirmTaxNumberHandler.ChallengeInvalidCode, stale.Error?.Code);

        Assert.Null(World.Verifier.Last);
        Assert.Null(ConfirmedAt(World.SignerA));
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Action == AuditActions.TaxNumberConfirmed);
    }

    [Fact]
    public void The_token_is_protected_and_read_on_the_applications_clock()
    {
        var clock = new DocumentWorld.ManualClock(DocumentWorld.Start);
        var challenges = new TaxNumberChallenges(World.DataProtection, Site, clock);
        var account = Guid.NewGuid();

        var (token, challenge) = challenges.Issue(account, "1234567899", "owner@example.com");
        var read = challenges.Read(token);

        Assert.NotNull(read);
        Assert.Equal((account, "1234567899", "owner@example.com", DocumentWorld.Start), (read.UserId, read.TaxNumber, read.Email, read.IssuedAt));
        Assert.Equal(challenge.Nonce, read.Nonce);
        Assert.Equal(32, read.Nonce.Length);
        Assert.Equal("https://cabinet.example.com", read.SiteUrl);
        Assert.Equal(TaxNumberChallenges.DataOf(challenge), TaxNumberChallenges.DataOf(read));
        Assert.NotEqual(challenge.Nonce, challenges.Issue(account, "1234567899", "owner@example.com").Challenge.Nonce);

        // The longest address still makes a token that is read back.
        var longest = new string('a', 64) + "@" + new string('b', User.EmailMaxLength - 70) + ".test";
        Assert.Equal(longest, challenges.Read(challenges.Issue(account, "1234567899", longest).Token)?.Email);

        // Together with the longest address of the cabinet too; a longer one is never cut.
        const string prefix = "https://";
        var longestSite = prefix + new string('s', TaxNumberChallenges.MaxSiteLength - prefix.Length);
        var faraway = new TaxNumberChallenges(World.DataProtection, Options.Create(new EmailOptions { SiteUrl = longestSite + "/" }), clock);
        var both = challenges.Read(faraway.Issue(account, "1234567899", longest).Token);
        Assert.Equal((longestSite, longest), (both?.SiteUrl, both?.Email));
        var tooLong = new TaxNumberChallenges(World.DataProtection, Options.Create(new EmailOptions { SiteUrl = longestSite + "s" }), clock);
        Assert.Throws<InvalidOperationException>(() => tooLong.Issue(account, "1234567899", longest));

        // Another purpose's keys open nothing; a moment past the lifetime or far ahead neither.
        Assert.Null(new TaxNumberChallenges(new OtherPurpose(World.DataProtection), Site, clock).Read(token));
        clock.Now = DocumentWorld.Start + TaxNumberChallenges.Lifetime - TimeSpan.FromSeconds(1);
        Assert.NotNull(challenges.Read(token));
        clock.Now = DocumentWorld.Start + TaxNumberChallenges.Lifetime;
        Assert.Null(challenges.Read(token));
        clock.Now = DocumentWorld.Start - TimeSpan.FromMinutes(5);
        Assert.Null(challenges.Read(token));
    }

    [Fact]
    public void The_statement_of_a_token_is_the_same_on_a_server_with_another_address()
    {
        // Review R2-X04: the bytes were rebuilt with the address of the server that confirms, so a statement signed right
        // before Email:SiteUrl changed (or issued by a server configured differently) confirmed nothing.
        var clock = new DocumentWorld.ManualClock(DocumentWorld.Start);
        var issuer = new TaxNumberChallenges(World.DataProtection, Site, clock);
        var moved = new TaxNumberChallenges(World.DataProtection, Options.Create(new EmailOptions { SiteUrl = "https://moved.example.org" }), clock);

        var (token, challenge) = issuer.Issue(Guid.NewGuid(), "1234567899", "owner@example.com");
        var read = moved.Read(token);

        Assert.NotNull(read);
        var statement = TaxNumberChallenges.DataOf(read);
        Assert.Equal(TaxNumberChallenges.DataOf(challenge), statement);
        Assert.Contains("https://cabinet.example.com\n", Encoding.UTF8.GetString(statement), StringComparison.Ordinal);
    }

    [Fact]
    public void A_token_whose_content_does_not_fit_its_lengths_is_read_as_nothing()
    {
        var clock = new DocumentWorld.ManualClock(DocumentWorld.Start);
        var challenges = new TaxNumberChallenges(World.DataProtection, Site, clock);
        var protector = World.DataProtection.CreateProtector(TaxNumberChallenges.Purpose);
        var payload = protector.Unprotect(WebEncoders.Base64UrlDecode(challenges.Issue(Guid.NewGuid(), "1234567899", "owner@example.com").Token));
        const int lengthAt = 1 + 16 + 8 + 32 + 10;

        Assert.NotNull(Reread(payload));

        // No address of the cabinet, one that leaves no e-mail, one past the end and one over the limit; another version.
        foreach (var length in new[] { 0, payload.Length - lengthAt - 2, payload.Length, ushort.MaxValue })
        {
            var changed = payload.ToArray();
            BinaryPrimitives.WriteUInt16BigEndian(changed.AsSpan(lengthAt, 2), (ushort)length);
            Assert.Null(Reread(changed));
        }

        var earlier = payload.ToArray();
        earlier[0] = 2;
        Assert.Null(Reread(earlier));
        Assert.Null(Reread(payload[..lengthAt]));

        TaxNumberChallenge? Reread(byte[] content) => challenges.Read(WebEncoders.Base64UrlEncode(protector.Protect(content)));
    }

    [Fact]
    public void The_statement_names_the_cabinet_the_number_and_the_account_line_by_line()
    {
        // Reviews R2-W02, R3-W06, R6-W01: the bytes the key signs are exactly the text the browser shows, in UTF-8 with
        // line feeds, naming the cabinet (its name and public address), the number, the account (its e-mail and
        // identifier), the one-time code and the moment.
        var account = Guid.Parse("0196a3b0-0000-7000-8000-000000000001");
        var challenge = new TaxNumberChallenge(account, "1234567899", "owner@example.com", "https://cabinet.example.com", [.. Enumerable.Range(0, 32).Select(static i => (byte)i)], new DateTimeOffset(2026, 12, 1, 8, 30, 15, TimeSpan.Zero));

        var data = TaxNumberChallenges.DataOf(challenge);

        Assert.Equal(
            "Заява про підтвердження РНОКПП\n"
            + "\n"
            + "Кабінет: Кабінет організаційних документів (ODC), https://cabinet.example.com\n"
            + "Я підтверджую, що реєстраційний номер облікової картки платника податків (РНОКПП) 1234567899 належить мені, і прив'язую його до свого облікового запису в цьому кабінеті.\n"
            + "Обліковий запис: owner@example.com (ідентифікатор 0196a3b0-0000-7000-8000-000000000001)\n"
            + "Одноразовий код: 000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f\n"
            + "Час (UTC): 2026-12-01T08:30:15Z\n"
            + "Цим підписом я підтверджую лише РНОКПП і не підписую жодного документа.\n",
            Encoding.UTF8.GetString(data));
        Assert.DoesNotContain((byte)'\r', data);
        Assert.Equal(data, new UTF8Encoding(false, true).GetBytes(new UTF8Encoding(false, true).GetString(data)));
    }

    [Fact]
    public async Task A_statement_naming_a_former_address_confirms_nothing()
    {
        // Review R2-W02: the statement names the account by its e-mail; once the address changed it names another one.
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        using var key = keys.Issue(number);
        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        var data = Convert.FromBase64String(issued.Data!);
        var stored = World.World.Master.Users.Single(u => u.Id == World.SignerA.Id);
        stored.Email = "moved.signer@example.com";
        stored.NormalizedEmail = stored.Email.ToUpperInvariant();
        World.World.Master.SaveChanges();

        var confirmed = await ConfirmAsync(issued, Sign(data, key, World.Clock.Now.AddMinutes(-1)));

        Assert.Equal(ConfirmTaxNumberHandler.ChallengeInvalidCode, confirmed.Error?.Code);
        Assert.Null(ConfirmedAt(World.SignerA));
    }

    [Fact]
    public async Task A_signature_of_other_bytes_a_detached_one_or_another_persons_key_confirms_nothing()
    {
        using var keys = new TestKeys(World);
        var number = Unconfirm(World.SignerA);
        using var key = keys.Issue(number);
        using var other = keys.Issue("3000011113");
        var issued = (await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        var data = Convert.FromBase64String(issued.Data!);
        var at = World.Clock.Now.AddMinutes(-1);

        Assert.Equal("signature_document_mismatch", (await ConfirmAsync(issued, Sign(Encoding.UTF8.GetBytes("Інший текст"), key, at))).Error?.Code);
        Assert.Equal("signature_document_mismatch", (await ConfirmAsync(issued, Sign(data, key, at, detached: true))).Error?.Code);
        Assert.Equal("certificate_other_person", (await ConfirmAsync(issued, Sign(data, other, at))).Error?.Code);
        Assert.Equal("signature_unreadable", (await ConfirmAsync(issued, "не base64")).Error?.Code);

        Assert.Null(ConfirmedAt(World.SignerA));
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Action == AuditActions.TaxNumberConfirmed);
    }

    [Fact]
    public async Task A_number_another_account_confirmed_is_refused_only_once_the_key_proved_it()
    {
        // An administrator typed the number of a person who confirmed it into another account (a stooge): its
        // signatures are refused as unconfirmed — telling nothing of the other account — and the number is refused as
        // taken only after a signature of the challenge with the key carrying it.
        using var keys = new TestKeys(World);
        var number = World.SignerA.TaxNumber!;
        World.SetTaxNumber(World.SignerA2, number, confirmed: false);
        ProveAddress(World.SignerA2);
        var id = await CreateAsync(submit: true, signers: [World.SignerA2]);

        var signed = await SignAsync(World.SignerA2, id);
        Assert.Equal(SignerTaxNumbers.UnconfirmedCode, signed.Error?.Code);
        Assert.Equal(ErrorType.Conflict, signed.Failure());

        var issued = (await World.As(World.SignerA2).SendAsync(new IssueTaxNumberChallengeCommand())).Ok();
        Assert.False(issued.Confirmed);
        using var key = keys.Issue(number);
        var taken = await World.As(World.SignerA2).SendAsync(new ConfirmTaxNumberCommand(issued.Challenge!, Sign(Convert.FromBase64String(issued.Data!), key, World.Clock.Now.AddMinutes(-1))));

        Assert.Equal(SignerTaxNumbers.TakenCode, taken.Error?.Code);
        Assert.Equal(ErrorType.Conflict, taken.Failure());
        Assert.Null(ConfirmedAt(World.SignerA2));
        Assert.Equal(DocumentWorld.Start, ConfirmedAt(World.SignerA));

        // A refused binding keeps no evidence and tells nobody.
        Assert.Empty(World.World.Master.Set<TaxNumberConfirmation>().AsNoTracking().ToList());
        Assert.DoesNotContain(World.World.Emails.Sent, static m => m.Subject.Contains("РНОКПП", StringComparison.Ordinal));

        // Review R2-Q01: the refusal is audited in the platform's trail — the account that proved the key, the account
        // that holds the number and the certificate, never the number — so a platform administrator learns of it.
        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.TaxNumberTaken);
        Assert.Equal(World.SignerA2.Id.ToString(), entry.EntityId);
        Assert.Contains(World.SignerA.Id.ToString(), entry.Details, StringComparison.Ordinal);
        Assert.DoesNotContain(number, entry.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_document_signature_never_binds_a_number()
    {
        // Review R2-V01: a signature the owner made of any bytes (a document signed elsewhere) proves nothing about the
        // account it is sent from; the turn may be taken (the window confirms after reading the key), the signature not.
        Unconfirm(World.SignerA);
        var id = await CreateAsync(submit: true, signers: [World.SignerA]);

        Assert.True((await World.As(World.SignerA).SendAsync(new BeginSigningTurnCommand(id))).IsSuccess);
        var signed = await SignAsync(World.SignerA, id);

        Assert.Equal(SignerTaxNumbers.UnconfirmedCode, signed.Error?.Code);
        Assert.Null(World.Verifier.Last);
        Assert.Null(ConfirmedAt(World.SignerA));
        Assert.Empty((await GetAsync(World.AuthorA, id)).Signatures);
    }

    [Fact]
    public async Task Without_a_number_no_challenge_is_issued_and_the_message_names_who_enters_it()
    {
        World.SetTaxNumber(World.SignerA, null, confirmed: false);

        var employee = await World.As(World.SignerA).SendAsync(new IssueTaxNumberChallengeCommand());
        Assert.Equal(SignerTaxNumbers.RequiredCode, employee.Error?.Code);
        Assert.Equal(ErrorType.Forbidden, employee.Failure());
        Assert.Contains("Попросіть адміністратора", employee.Error!.Message, StringComparison.Ordinal);

        // A platform administrator enters their own number in the profile.
        var administrator = await World.As(World.SignerA, permissions: new HashSet<string>([Permissions.Administration.AllOrganizations, Permissions.Documents.Sign])).SendAsync(new IssueTaxNumberChallengeCommand());
        Assert.Equal(SignerTaxNumbers.RequiredCode, administrator.Error?.Code);
        Assert.Contains("у профілі", administrator.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Confirmations_are_limited_per_person()
    {
        var options = new ODC.Platform.Security.RateLimitOptions();
        Assert.Equal(20, options.TaxNumberConfirmations);
        var person = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", World.SignerA.Id.ToString())], "Jwt")),
        };
        Assert.Equal($"tax-number-confirmations:{World.SignerA.Id}", PersonRateLimits.Within(person, SigningController.TaxNumberConfirmationsPolicy, options.TaxNumberConfirmations, TimeSpan.FromHours(1)).PartitionKey);
        Assert.StartsWith("tax-number-confirmations:", PersonRateLimits.Within(new Microsoft.AspNetCore.Http.DefaultHttpContext(), SigningController.TaxNumberConfirmationsPolicy, 20, TimeSpan.FromHours(1)).PartitionKey, StringComparison.Ordinal);
    }

    /// <summary>
    /// Makes a CAdES signature of bytes with a signing time.
    /// </summary>
    /// <param name="data">The signed bytes.</param>
    /// <param name="certificate">The certificate with its key.</param>
    /// <param name="at">The signing time.</param>
    /// <param name="detached">Whether the bytes stay outside the signature.</param>
    /// <returns>The base64 of the signature file.</returns>
    private static string Sign(byte[] data, X509Certificate2 certificate, DateTimeOffset at, bool detached = false)
    {
        var cms = new SignedCms(new ContentInfo(data), detached);
        var signer = new CmsSigner(certificate) { DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), IncludeOption = X509IncludeOption.EndCertOnly };
        signer.SignedAttributes.Add(new Pkcs9SigningTime(at.UtcDateTime));
        cms.ComputeSignature(signer);
        return Convert.ToBase64String(cms.Encode());
    }

    /// <summary>
    /// Takes the confirmation of the number of an account back (the number stays): the state of a number an
    /// administrator entered, with the address its owner proved.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <returns>The number.</returns>
    private string Unconfirm(User user)
    {
        var number = user.TaxNumber!;
        World.SetTaxNumber(user, number, confirmed: false);
        ProveAddress(user);
        return number;
    }

    /// <summary>
    /// Marks the account's address as proven by its owner (a challenge is issued only then: review R2-Y01).
    /// </summary>
    /// <param name="user">The account.</param>
    private void ProveAddress(User user)
    {
        var account = World.World.Master.Users.Single(u => u.Id == user.Id);
        World.World.Master.Entry(account).Reload();
        account.EmailConfirmed = true;
        World.World.Master.SaveChanges();
    }

    /// <summary>
    /// When the account's number was confirmed, as the database holds it.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <returns>The moment, or <see langword="null"/>.</returns>
    private DateTimeOffset? ConfirmedAt(User user)
        => World.World.Master.Users.AsNoTracking().Where(u => u.Id == user.Id).Select(static u => u.TaxNumberConfirmedAt).Single();

    /// <summary>
    /// Sends a confirmation of SignerA.
    /// </summary>
    /// <param name="issued">The challenge.</param>
    /// <param name="signature">The base64 of the signature.</param>
    /// <returns>The result.</returns>
    private Task<Result> ConfirmAsync(TaxNumberChallengeDto issued, string signature)
        => World.As(World.SignerA).SendAsync(new ConfirmTaxNumberCommand(issued.Challenge!, signature));

    /// <summary>
    /// A test certification authority whose signatures the server's real verifier checks in place of the script.
    /// </summary>
    private sealed class TestKeys : IDisposable
    {
        /// <summary>
        /// The world whose verifier answers with the real one.
        /// </summary>
        private readonly DocumentWorld _world;

        /// <summary>
        /// The authority.
        /// </summary>
        private readonly TestAuthority _authority = new();

        /// <summary>
        /// The PDF checks of the verifier.
        /// </summary>
        private readonly PdfInspection _pdf = new(PdfLimits.Default);

        /// <summary>
        /// The XML checks of the verifier.
        /// </summary>
        private readonly XadesInspection _xml = new(XadesLimits.Default);

        /// <summary>
        /// Initializes a new instance of the <see cref="TestKeys"/> class.
        /// </summary>
        /// <param name="world">The world.</param>
        public TestKeys(DocumentWorld world)
        {
            _world = world;
            world.Verifier.Inner = new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, _xml);
        }

        /// <summary>
        /// Issues a qualified signing certificate carrying a taxpayer number, in force at the world's moment.
        /// </summary>
        /// <param name="taxNumber">The number.</param>
        /// <returns>The certificate with its key.</returns>
        public X509Certificate2 Issue(string taxNumber)
            => _authority.Issue(TestAuthority.Person("Бондар", "Богдан", taxNumber), DocumentWorld.Start.AddYears(-1), DocumentWorld.Start.AddYears(1));

        /// <summary>
        /// Gives the verification back to the script (the scripted signatures of documents).
        /// </summary>
        public void Detach() => _world.Verifier.Inner = null;

        /// <inheritdoc />
        public void Dispose()
        {
            Detach();
            _authority.Dispose();
            _pdf.Dispose();
            _xml.Dispose();
        }
    }

    /// <summary>
    /// A server without the IIT library.
    /// </summary>
    private sealed class NoNationalLibrary : INationalSignatures
    {
        /// <inheritdoc />
        public NationalSignatureResult Verify(byte[] signature, byte[] document, X509Certificate2 signer, NationalSignaturePriority priority) => NationalSignatureResult.Unavailable;

        /// <inheritdoc />
        public NationalSignatureResult VerifyTimeStamp(byte[] token, byte[] data, NationalSignaturePriority priority) => NationalSignatureResult.Unavailable;

        /// <inheritdoc />
        public NationalSignatureResult VerifyAsic(byte[] container, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority) => NationalSignatureResult.Unavailable;

        /// <inheritdoc />
        public X509Certificate2? XmlSigner(byte[] xml, int index, NationalSignaturePriority priority) => null;

        /// <inheritdoc />
        public NationalSignatureResult VerifyXml(byte[] xml, int index, IReadOnlyList<(string Uri, byte[] Data)> references, X509Certificate2 signer, X509Certificate2Collection carried, NationalSignaturePriority priority) => NationalSignatureResult.Unavailable;

        /// <inheritdoc />
        public NationalSignatureState Describe() => throw new NotSupportedException();
    }

    /// <summary>
    /// The same keys under another purpose (a token of another kind).
    /// </summary>
    /// <param name="inner">The provider.</param>
    private sealed class OtherPurpose(IDataProtectionProvider inner) : IDataProtectionProvider
    {
        /// <inheritdoc />
        public IDataProtector CreateProtector(string purpose) => inner.CreateProtector("ODC.Other");
    }
}
