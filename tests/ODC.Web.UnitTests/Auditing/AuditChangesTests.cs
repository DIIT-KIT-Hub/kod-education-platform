using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Auditing;

namespace ODC.Web.UnitTests.Auditing;

/// <summary>
/// The record of changes of an audit entry (<c>AuditChanges</c> through <c>PendingAuditInterceptor</c>): every entity the
/// action added, changed or removed with the entity before and after, secrets masked or left out, the saves of both
/// databases collected for the entry written next.
/// </summary>
public sealed class AuditChangesTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The test databases.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The entries waiting for the next save.
    /// </summary>
    private readonly PendingAudit _pending = new();

    /// <summary>
    /// The master database.
    /// </summary>
    private readonly MasterDbContext _db;

    /// <summary>
    /// The organizations' database.
    /// </summary>
    private readonly OrganizationDbContext _organization;

    /// <summary>
    /// Writes the entries.
    /// </summary>
    private readonly AuditLogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditChangesTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public AuditChangesTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        _db = new(new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions).AddInterceptors(new PendingAuditInterceptor(_pending, new OrganizationContext(), Scopes, new Actor(), TimeProvider.System)).Options);
        _organization = new(new DbContextOptionsBuilder<OrganizationDbContext>(database.OrganizationOptions).AddInterceptors(new PendingAuditInterceptor(_pending, new OrganizationContext(), Scopes, new Actor(), TimeProvider.System)).Options);
        _logger = new AuditLogger(_db, _pending, new Actor(), TimeProvider.System);
    }

    /// <summary>
    /// Gets a scope factory with no services (the platform copy of an audit entry is not needed here).
    /// </summary>
    private static IServiceScopeFactory Scopes { get; } = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _organization.Dispose();
    }

    [Fact]
    public void Private_content_shows_in_the_record_only_as_changed()
    {
        System.Reflection.PropertyInfo[] content =
        [
            typeof(ChatMessage).GetProperty(nameof(ChatMessage.Body))!,
            typeof(ChatMessage).GetProperty(nameof(ChatMessage.Text))!,
            typeof(ChatAttachment).GetProperty(nameof(ChatAttachment.FileName))!,
            typeof(Document).GetProperty(nameof(Document.Description))!,
            typeof(DocumentSigner).GetProperty(nameof(DocumentSigner.Comment))!,
            typeof(SentVersion).GetProperty(nameof(SentVersion.Description))!,
            typeof(SentVersionSigner).GetProperty(nameof(SentVersionSigner.Comment))!,
            typeof(SignedFile).GetProperty(nameof(SignedFile.Title))!,
            typeof(SignedFile).GetProperty(nameof(SignedFile.Signature))!,
            typeof(SignedFileOriginal).GetProperty(nameof(SignedFileOriginal.File))!,
            typeof(SignerCertificate).GetProperty(nameof(SignerCertificate.SubjectTaxId))!,
            typeof(NewsComment).GetProperty(nameof(NewsComment.Body))!,
            typeof(TicketMessage).GetProperty(nameof(TicketMessage.Body))!,
            typeof(TicketAttachment).GetProperty(nameof(TicketAttachment.FileName))!,
        ];
        Type[] numerous = [typeof(ChatMessage), typeof(ChatAttachment), typeof(ChatReaction), typeof(HiddenChatMessage), typeof(NewsReaction), typeof(NewsView)];

        Assert.All(content, static p => Assert.True(Attribute.IsDefined(p, typeof(AuditMaskAttribute)), p.DeclaringType!.Name + "." + p.Name));
        Assert.All(numerous, static t => Assert.True(Attribute.IsDefined(t, typeof(AuditBriefAttribute)), t.Name));
    }

    [Fact]
    public void Complex_properties_are_recorded_under_their_path_and_a_masked_one_shows_only_masks()
    {
        var certificate = new SignerCertificate("Литвин Олена", null, "1234567890", "Тестовий КНЕДП", "0A1B", null, null);
        var signature = new StoredFile("contract.pdf.p7s", "application/pkcs7-signature", 10, new string('a', 64), "signed/contract-key");
        var original = new StoredFile("contract.pdf", "application/pdf", 20, new string('b', 64), "signed/original-key");
        var verified = new SignedFile(Guid.NewGuid(), SignatureFormat.CAdES, SignaturePackaging.Detached, null, ["contract.pdf"], signature, [original], new SignedFileVerification(certificate, DateTimeOffset.UtcNow, SignatureCheck.Server, null), DateTimeOffset.UtcNow);
        var unverified = new SignedFile(Guid.NewGuid(), SignatureFormat.CAdES, SignaturePackaging.Enveloped, null, ["act.xml"], signature, [], SignedFileVerification.Verified(certificate, DateTimeOffset.UtcNow, SignatureCheck.Server), DateTimeOffset.UtcNow);
        _organization.AddRange(verified, unverified);

        // A copy an earlier version kept without the server's check has no certificate: the nullable complex property.
        _organization.Entry(unverified).ComplexProperty(nameof(SignedFile.Certificate)).CurrentValue = null;

        var changes = AuditChanges.Describe(_organization.ChangeTracker);

        var file = Assert.Single(changes, c => c.Key == verified.Id.ToString());
        Assert.Equal("0A1B", file.After!["Certificate.SerialNumber"]);
        Assert.Equal("Литвин Олена", file.After["Certificate.SubjectFullName"]);
        Assert.Equal("***", file.After["Certificate.SubjectTaxId"]);
        Assert.Equal("***", file.After["Signature.FileName"]);
        Assert.Equal("***", file.After["Signature.Sha256"]);
        Assert.Equal("***", file.After["Title"]);
        var kept = Assert.Single(changes, static c => c.Entity == nameof(SignedFileOriginal));
        Assert.Equal("***", kept.After!["File.FileName"]);
        Assert.Null(Assert.Single(changes, c => c.Key == unverified.Id.ToString()).After!["Certificate.SerialNumber"]);
        var json = AuditChanges.Write(changes)!;
        Assert.DoesNotContain("contract", json, StringComparison.Ordinal);
        Assert.DoesNotContain("act.xml", json, StringComparison.Ordinal);
        Assert.DoesNotContain("1234567890", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_complex_property_that_changed_is_named_by_its_path()
    {
        var file = new StoredFile("old.pdf", "application/pdf", 1, new string('a', 64), "documents/old");
        var before = new SignerCertificate("Литвин Олена", null, null, "Тестовий КНЕДП", "0B", null, null);
        var signature = new SignedFile(Guid.NewGuid(), SignatureFormat.CAdES, SignaturePackaging.Enveloped, null, ["a.txt"], file, [], SignedFileVerification.Verified(before, DateTimeOffset.UtcNow, SignatureCheck.Server), DateTimeOffset.UtcNow);
        _organization.Attach(signature);
        _organization.Entry(signature).ComplexProperty(static s => s.Certificate).CurrentValue = new SignerCertificate("Литвин Олена", null, null, "Тестовий КНЕДП", "0C", null, null);

        var change = Assert.Single(AuditChanges.Describe(_organization.ChangeTracker));

        Assert.Equal(AuditChangeState.Modified, change.State);
        Assert.Contains("Certificate.SerialNumber", change.Changed!);
        Assert.Equal("0B", change.Before!["Certificate.SerialNumber"]);
        Assert.Equal("0C", change.After!["Certificate.SerialNumber"]);
    }

    [Fact]
    public void Content_written_in_great_numbers_gets_a_brief_record_of_its_identifiers()
    {
        var chatId = Guid.NewGuid();
        var authorId = Guid.NewGuid();
        var message = new ChatMessage(chatId, 7, authorId, Guid.NewGuid(), "<p>Привіт</p>", "Привіт", []);
        _organization.Add(message);

        var change = Assert.Single(AuditChanges.Describe(_organization.ChangeTracker));

        Assert.Equal(nameof(ChatMessage), change.Entity);
        Assert.Equal(message.Id.ToString(), change.Key);
        Assert.Equal(chatId.ToString(), change.After!["ChatId"]);
        Assert.Equal(authorId.ToString(), change.After["AuthorId"]);
        Assert.False(change.After.ContainsKey("Body"));
        Assert.False(change.After.ContainsKey("Sequence"));
        Assert.False(change.After.ContainsKey("CreatedAt"));

        _organization.ChangeTracker.Clear();
        _organization.Attach(message);
        message.Edit("<p>Інше</p>", "Інше", DateTimeOffset.UtcNow);
        var edited = Assert.Single(AuditChanges.Describe(_organization.ChangeTracker));
        Assert.Contains("Body", edited.Changed!);
        Assert.False(edited.After!.ContainsKey("Body"));
    }

    [Fact]
    public void What_a_type_records_is_read_once()
    {
        var type = _organization.Model.FindEntityType(typeof(ChatMessage))!;

        Assert.Same(AuditChanges.ShapeOf(type), AuditChanges.ShapeOf(type));
    }

    [Fact]
    public async Task An_added_entity_is_recorded_after_and_not_before()
    {
        var type = new UnitType("dept", "Відділ", isOrganization: false);
        _db.UnitTypes.Add(type);
        _logger.Add("unit-type.created", "UnitType", type.Id.ToString(), "Відділ");
        await _db.SaveChangesAsync(Token);

        var change = Assert.Single(await ChangesAsync(_db));
        Assert.Equal("UnitType", change.Entity);
        Assert.Equal(type.Id.ToString(), change.Key);
        Assert.Equal(AuditChangeState.Added, change.State);
        Assert.Null(change.Before);
        Assert.Equal("Відділ", change.After!["Name"]);
        Assert.Equal("DEPT", change.After["Code"]);
        Assert.Null(change.Changed);
    }

    [Fact]
    public async Task A_changed_entity_is_recorded_whole_before_and_after_with_the_names_of_what_changed()
    {
        var type = new UnitType("dept", "Відділ", isOrganization: false);
        _db.UnitTypes.Add(type);
        await _db.SaveChangesAsync(Token);

        type.Update("dept", "Управління", "Опис", null, isOrganization: false, sortOrder: type.SortOrder);
        _logger.Add("unit-type.updated", "UnitType", type.Id.ToString(), "Управління");
        await _db.SaveChangesAsync(Token);

        var change = Assert.Single(await ChangesAsync(_db));
        Assert.Equal(AuditChangeState.Modified, change.State);
        Assert.Equal("Відділ", change.Before!["Name"]);
        Assert.Equal("Управління", change.After!["Name"]);
        Assert.Equal("DEPT", change.Before["Code"]);
        Assert.Equal("DEPT", change.After["Code"]);
        Assert.Equal(["Description", "Name"], change.Changed!.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_removed_entity_is_recorded_before_and_not_after()
    {
        var type = new UnitType("dept", "Відділ", isOrganization: false);
        _db.UnitTypes.Add(type);
        await _db.SaveChangesAsync(Token);

        _db.UnitTypes.Remove(type);
        _logger.Add("unit-type.deleted", "UnitType", type.Id.ToString(), "Відділ");
        await _db.SaveChangesAsync(Token);

        var change = Assert.Single(await ChangesAsync(_db));
        Assert.Equal(AuditChangeState.Deleted, change.State);
        Assert.Equal("Відділ", change.Before!["Name"]);
        Assert.Null(change.After);
    }

    [Fact]
    public async Task Secrets_show_only_that_they_changed()
    {
        var organization = new Organization(Guid.NewGuid(), "SEC", "Секрети", "odc_org_sec");
        organization.BeginCreation("owner-password", "app-password", "file-key");
        _db.Organizations.Add(organization);
        _logger.Add("organization.created", "Organization", organization.Id.ToString(), "Секрети");
        await _db.SaveChangesAsync(Token);

        var json = (await _db.AuditEntries.AsNoTracking().SingleAsync(Token)).Changes;
        Assert.DoesNotContain("owner-password", json, StringComparison.Ordinal);
        Assert.DoesNotContain("app-password", json, StringComparison.Ordinal);
        Assert.DoesNotContain("file-key", json, StringComparison.Ordinal);
        var change = Assert.Single(AuditChange.ReadAll(json), static c => c.Entity == "Organization");
        Assert.Equal("***", change.After!["OwnerPassword"]);
        Assert.Equal("SEC", change.After["Code"]);
    }

    [Fact]
    public async Task The_changes_of_both_databases_go_with_the_entry_of_the_action()
    {
        var type = new UnitType("dept", "Відділ", isOrganization: false);
        _db.UnitTypes.Add(type);
        await _db.SaveChangesAsync(Token);

        // The master saves first, the entry waits for the organization's save and takes both changes with it.
        _logger.Add("unit.created", "OrganizationUnit", null, "Відділ", AuditTrail.Organization);
        type.Update("dept", "Управління", null, null, isOrganization: false, sortOrder: type.SortOrder);
        await _db.SaveChangesAsync(Token);
        Assert.Empty(await _db.AuditEntries.AsNoTracking().ToListAsync(Token));
        var unit = new OrganizationUnit("HR", "Відділ кадрів", type.Id, null);
        _organization.OrganizationUnits.Add(unit);
        await _organization.SaveChangesAsync(Token);

        var changes = await ChangesAsync(_organization);
        Assert.Equal(["UnitType", "OrganizationUnit"], changes.Select(static c => c.Entity));
    }

    [Fact]
    public async Task A_key_the_database_numbers_in_the_save_is_not_shown_as_its_placeholder()
    {
        var role = new Role("auditor", "Аудитор", null, isSystem: false);
        role.SetPermissions(["documents.view"]);
        _db.Roles.Add(role);
        _logger.Add("role.created", "Role", role.Id.ToString(), "Аудитор");
        await _db.SaveChangesAsync(Token);

        var permission = Assert.Single(await ChangesAsync(_db), static c => c.Entity == "RolePermission");
        Assert.Null(permission.Key);
        Assert.Null(permission.After!["Id"]);
        Assert.Equal("documents.view", permission.After["ClaimValue"]);
    }

    [Fact]
    public async Task A_save_without_a_waiting_entry_records_nothing_and_an_action_that_changed_nothing_has_no_record()
    {
        _db.UnitTypes.Add(new UnitType("dept", "Відділ", isOrganization: false));
        await _db.SaveChangesAsync(Token);
        _logger.Add("auth.signed-out");
        await _db.SaveChangesAsync(Token);

        var entry = Assert.Single(await _db.AuditEntries.AsNoTracking().ToListAsync(Token));
        Assert.Null(entry.Changes);
    }

    [Fact]
    public async Task A_password_set_or_changed_shows_that_the_hash_changed_never_the_hash()
    {
        var user = new User("petrenko@odc.local", "Петренко", "Іван", null) { PasswordHash = "AQAAAAIAAYagAAAAEold" };
        _db.Users.Add(user);
        await _db.SaveChangesAsync(Token);

        _logger.Add(AuditActions.PasswordChanged, "User", user.Id.ToString());
        user.PasswordHash = "AQAAAAIAAYagAAAAEnew";
        user.SecurityStamp = "NEWSTAMP";
        await _db.SaveChangesAsync(Token);

        var change = Assert.Single(await ChangesAsync(_db));
        Assert.Contains("PasswordHash", change.Changed!);
        Assert.Contains("SecurityStamp", change.Changed!);
        Assert.Equal("***", change.Before!["PasswordHash"]);
        Assert.Equal("***", change.After!["PasswordHash"]);
        var json = (await _db.AuditEntries.AsNoTracking().SingleAsync(Token)).Changes!;
        Assert.DoesNotContain("AQAAAAIAAYagAAAAE", json, StringComparison.Ordinal);
        Assert.DoesNotContain("NEWSTAMP", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Inside_a_command_a_change_without_an_entry_of_its_own_is_audited_with_the_command_name()
    {
        _pending.Begin("RenameUnitType");
        var type = new UnitType("dept", "Відділ", isOrganization: false);
        _db.UnitTypes.Add(type);
        await _db.SaveChangesAsync(Token);
        _pending.End();

        var entry = Assert.Single(await _db.AuditEntries.AsNoTracking().ToListAsync(Token));
        Assert.Equal(AuditActions.DataChanged, entry.Action);
        Assert.Equal("RenameUnitType", entry.Details);
        Assert.Equal("UnitType", entry.EntityType);
        Assert.Equal(type.Id.ToString(), entry.EntityId);
        Assert.Equal("Петренко Іван", entry.UserName);
        Assert.Equal(AuditChangeState.Added, Assert.Single(AuditChange.ReadAll(entry.Changes)).State);
    }

    [Theory]
    [InlineData(1, "Коваленко Марія Андріївна")]
    [InlineData(2, null)]
    public async Task A_request_nobody_is_signed_in_for_yet_is_audited_under_the_only_account_it_changes(int accounts, string? name)
    {
        // The steps of a sign-in save the account before there is a current user: the entry stood without a person.
        var users = Enumerable.Range(0, accounts).Select(static i => new User($"person{i}@odc.local", "Коваленко", "Марія", "Андріївна")).ToList();
        await using var anonymous = new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(_database.MasterOptions)
            .AddInterceptors(new PendingAuditInterceptor(_pending, new OrganizationContext(), Scopes, new Actor(isSignedIn: false), TimeProvider.System)).Options);
        anonymous.Users.AddRange(users);
        await anonymous.SaveChangesAsync(Token);

        _pending.Begin("SignInWithPasskeyCommand");
        users.ForEach(static u => u.TwoFactorEnabled = true);
        await anonymous.SaveChangesAsync(Token);
        _pending.End();

        var entry = Assert.Single(await anonymous.AuditEntries.AsNoTracking().ToListAsync(Token));
        Assert.Equal(AuditActions.DataChanged, entry.Action);
        Assert.Equal(name, entry.UserName);
        Assert.Equal(name is null ? null : users[0].Id, entry.UserId);
        Assert.Equal("203.0.113.7", entry.IpAddress);
    }

    [Fact]
    public async Task A_later_save_of_the_command_continues_its_action_in_an_entry_of_its_own()
    {
        var organization = new Organization(Guid.NewGuid(), "ROT", "Ротація", "odc_org_rot");
        organization.BeginCreation("owner-1", "app-1", "file-key");
        organization.Activate();
        _db.Organizations.Add(organization);
        await _db.SaveChangesAsync(Token);

        // The two phases of a rotation: the new passwords wait, then they become the current ones.
        _pending.Begin("RotateOrganizationPasswords");
        _logger.Add(AuditActions.OrganizationPasswordsRotated, "Organization", organization.Id.ToString(), "Нові паролі");
        organization.BeginPasswordChange("owner-2", "app-2");
        await _db.SaveChangesAsync(Token);
        organization.CompletePasswordChange();
        await _db.SaveChangesAsync(Token);
        _pending.End();

        var entries = await _db.AuditEntries.AsNoTracking().OrderBy(static e => e.OccurredAt).ToListAsync(Token);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, static e => Assert.Equal(AuditActions.OrganizationPasswordsRotated, e.Action));
        Assert.All(entries, static e => Assert.Equal("Нові паролі", e.Details));
        var second = Assert.Single(AuditChange.ReadAll(entries[1].Changes));
        Assert.Contains("OwnerPassword", second.Changed!);
        Assert.Contains("AppPassword", second.Changed!);
        Assert.Equal("***", second.After!["OwnerPassword"]);
        Assert.DoesNotContain("owner-2", entries[1].Changes!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_later_save_of_the_command_names_the_entity_it_changed_not_the_first_one()
    {
        _pending.Begin("ImportUsers");
        var first = new UnitType("dept", "Відділ", isOrganization: false);
        _db.UnitTypes.Add(first);
        _logger.Add(AuditActions.UnitTypeChanged, "UnitType", first.Id.ToString(), "Відділ");
        await _db.SaveChangesAsync(Token);
        var second = new UnitType("sector", "Сектор", isOrganization: false);
        _db.UnitTypes.Add(second);
        await _db.SaveChangesAsync(Token);
        var role = new Role("reviewer", "Рецензент", null, isSystem: false);
        _db.Roles.Add(role);
        await _db.SaveChangesAsync(Token);
        _pending.End();

        var entries = await _db.AuditEntries.AsNoTracking().OrderBy(static e => e.OccurredAt).ToListAsync(Token);
        Assert.Equal([first.Id.ToString(), second.Id.ToString(), role.Id.ToString()], entries.Select(static e => e.EntityId));
        Assert.Equal(["UnitType", "UnitType", "Role"], entries.Select(static e => e.EntityType));
        Assert.All(entries, static e => Assert.Equal(AuditActions.UnitTypeChanged, e.Action));
    }

    [Fact]
    public async Task A_new_authenticator_key_shows_as_a_masked_token_under_a_key_that_fits_its_column()
    {
        var user = new User("enrolled-with-a-long-address@odc.local", "Петренко", "Іван", null);
        _db.Users.Add(user);
        await _db.SaveChangesAsync(Token);

        _pending.Begin("EnrollAuthenticator");
        _db.Set<IdentityUserToken<Guid>>().Add(new IdentityUserToken<Guid> { UserId = user.Id, LoginProvider = "[AspNetUserStore]", Name = "AuthenticatorKey", Value = "JBSWY3DPEHPK3PXP" });
        await _db.SaveChangesAsync(Token);
        _pending.End();

        var entry = Assert.Single(await _db.AuditEntries.AsNoTracking().ToListAsync(Token));
        Assert.Equal("IdentityUserToken", entry.EntityType);
        Assert.True(entry.EntityId!.Length <= 64);
        var change = Assert.Single(AuditChange.ReadAll(entry.Changes));
        Assert.Equal("***", change.After!["Value"]);
        Assert.Equal("AuthenticatorKey", change.After["Name"]);
        Assert.DoesNotContain("JBSWY3DPEHPK3PXP", entry.Changes!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_save_that_lost_a_race_and_is_made_again_writes_its_entry_once()
    {
        // Review R1-Y04: a save that failed on the concurrency stamp left its entry added in the change tracker, so the
        // save made again after the account was read again (AccountSaves) wrote it besides an entry of its own.
        var user = new User("raced@odc.local", "Петренко", "Іван", null);
        _db.Users.Add(user);
        await _db.SaveChangesAsync(Token);

        _pending.Begin("UpdateProfile");
        _logger.Add(AuditActions.UserUpdated, "User", user.Id.ToString(), "Змінено raced@odc.local (профіль)");
        user.UpdatePersonalData("Петренко", "Петро", null, null);
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        var id = user.Id;
        var other = Guid.NewGuid().ToString();
        await _db.Database.ExecuteSqlAsync($"UPDATE users SET concurrency_stamp = {other} WHERE id = {id}", Token);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => _db.SaveChangesAsync(Token));

        await _db.Entry(user).ReloadAsync(Token);
        user.UpdatePersonalData("Петренко", "Петро", null, null);
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        await _db.SaveChangesAsync(Token);
        _pending.End();

        var entry = Assert.Single(await _db.AuditEntries.AsNoTracking().ToListAsync(Token));
        Assert.Equal(AuditActions.UserUpdated, entry.Action);
        Assert.Equal("Змінено raced@odc.local (профіль)", entry.Details);
        var change = Assert.Single(AuditChange.ReadAll(entry.Changes));
        Assert.Contains("FirstName", change.Changed!);
        Assert.Equal("Петро", change.After!["FirstName"]);
    }

    [Fact]
    public async Task An_attempt_the_command_threw_away_takes_its_entry_with_it()
    {
        // Review R1-Z02: a parallel signing discards its lost attempt and makes it again with an entry of its own, but the
        // interceptor gave the lost entry back, so the document was "signed" twice in the trail.
        var id = await AddAsync("signed@odc.local");
        _pending.Begin("AddSignature");
        await LoseAsync(id);

        _db.DiscardChanges();
        var again = await _db.Users.SingleAsync(u => u.Id == id, Token);
        _logger.Add("document.signed", "User", id.ToString(), "Друга спроба");
        again.UpdatePersonalData("Петренко", "Петро", null, null);
        await _db.SaveChangesAsync(Token);
        _pending.End();

        var entry = Assert.Single(await _db.AuditEntries.AsNoTracking().ToListAsync(Token));
        Assert.Equal("Друга спроба", entry.Details);
        Assert.Equal("Петро", Assert.Single(AuditChange.ReadAll(entry.Changes)).After!["FirstName"]);
    }

    [Fact]
    public async Task A_step_a_command_takes_back_leaves_no_entry_of_any_attempt()
    {
        // Review R2-Z02: a transaction run again (or a refusal after a failed save) says so, and neither the waiting entry
        // nor the one of the failed save reaches the trail with a later save.
        var id = await AddAsync("confirmed@odc.local");
        _pending.Begin("ConfirmTaxNumber");
        await LoseAsync(id);

        _logger.Discard();
        await _db.Entry(await _db.Users.SingleAsync(u => u.Id == id, Token)).ReloadAsync(Token);
        _logger.Add("signing.tax-number-confirmed", "User", id.ToString(), "Друга спроба");
        (await _db.Users.SingleAsync(u => u.Id == id, Token)).UpdatePersonalData("Петренко", "Петро", null, null);
        await _db.SaveChangesAsync(Token);
        Assert.Equal("Друга спроба", Assert.Single(await _db.AuditEntries.AsNoTracking().ToListAsync(Token)).Details);

        // One that only waited goes as well; a later entry is written as usual.
        _logger.Add("user.updated", "User", id.ToString(), "Відмовлено");
        _logger.Discard();
        _logger.Add("user.updated", "User", id.ToString(), "Збережено");
        await _db.SaveChangesAsync(Token);
        _pending.End();
        Assert.DoesNotContain(await _db.AuditEntries.AsNoTracking().ToListAsync(Token), static e => e.Details == "Відмовлено");
        Assert.Equal(2, await _db.AuditEntries.CountAsync(Token));
    }

    [Fact]
    public async Task An_entry_of_a_cancelled_or_refused_save_is_written_once_by_the_save_made_again()
    {
        var id = await AddAsync("again@odc.local");
        _pending.Begin("UpdateUser");
        var user = await _db.Users.SingleAsync(u => u.Id == id, Token);
        _logger.Add(AuditActions.UserUpdated, "User", id.ToString(), "Змінено");
        user.UpdatePersonalData("Петренко", "Петро", null, null);
        using (var cancelled = new CancellationTokenSource())
        {
            await cancelled.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _db.SaveChangesAsync(cancelled.Token));
        }

        // A save the database refuses (a language beyond its column), then the one that succeeds.
        _db.Entry(user).Property(static u => u.Language).CurrentValue = new string('u', 50);
        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync(Token));
        _db.Entry(user).Property(static u => u.Language).CurrentValue = null;
        _db.Entry(user).Property(static u => u.FirstName).CurrentValue = "Павло";
        await _db.SaveChangesAsync(Token);
        _pending.End();

        var entry = Assert.Single(await _db.AuditEntries.AsNoTracking().ToListAsync(Token));
        Assert.Equal("Змінено", entry.Details);
        Assert.Equal("Павло", Assert.Single(AuditChange.ReadAll(entry.Changes)).After!["FirstName"]);
    }

    [Fact]
    public async Task An_entry_written_at_once_whose_save_failed_is_nobodys_afterwards()
    {
        // A save the database refuses: a language beyond its column.
        var id = await AddAsync("refused@odc.local");
        var user = await _db.Users.SingleAsync(u => u.Id == id, Token);
        _db.Entry(user).Property(static u => u.Language).CurrentValue = new string('u', 50);
        await Assert.ThrowsAsync<DbUpdateException>(() => _logger.WriteAsync("auth.failed", id, "Іван", "Перша", Token));

        _db.Entry(user).Property(static u => u.Language).CurrentValue = null;
        await _logger.WriteAsync("auth.failed", id, "Іван", "Друга", Token);

        Assert.Equal("Друга", Assert.Single(await _db.AuditEntries.AsNoTracking().ToListAsync(Token)).Details);
    }

    [Fact]
    public async Task An_entry_written_at_once_does_not_depend_on_the_client_still_waiting()
    {
        // Review R1-C01: a client that closed the connection right after sending a wrong password left no trace of it.
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await _logger.WriteAsync("auth.failed", Guid.NewGuid(), "Іван", "Клієнт від'єднався", cancelled.Token);

        Assert.Equal("Клієнт від'єднався", Assert.Single(await _db.AuditEntries.AsNoTracking().ToListAsync(Token)).Details);
    }

    [Fact]
    public async Task Read_state_alone_leaves_no_entry_even_inside_a_command()
    {
        var user = new User("reader@odc.local", "Читач", "Іван", null);
        _db.Users.Add(user);
        await _db.SaveChangesAsync(Token);

        _pending.Begin("SignIn");
        user.RecordSignIn(DateTimeOffset.UtcNow);
        await _db.SaveChangesAsync(Token);
        _pending.End();

        Assert.Empty(await _db.AuditEntries.AsNoTracking().ToListAsync(Token));
    }

    [Fact]
    public void A_stored_record_still_reads()
    {
        // As PostgreSQL returns the jsonb of a record written when the state was a plain text.
        const string stored = """
            [{"key": "7", "after": {"Name": null}, "state": "Modified", "before": {"Name": "Відділ"}, "entity": "UnitType", "changed": ["Name"]},
             {"key": "8", "after": {"Name": "Нова"}, "state": "Added", "before": null, "entity": "UnitType", "changed": null},
             {"key": "9", "after": null, "state": "Deleted", "before": {"Name": "Стара"}, "entity": "UnitType", "changed": null},
             {"key": null, "after": null, "state": "Truncated", "before": null, "entity": "…", "changed": null}]
            """;

        var changes = AuditChange.ReadAll(stored);

        Assert.Equal([AuditChangeState.Modified, AuditChangeState.Added, AuditChangeState.Deleted, AuditChangeState.Truncated], changes.Select(static c => c.State));
        Assert.Equal(["7", "8", "9", null], changes.Select(static c => c.Key));
        Assert.Equal("Відділ", changes[0].Before!["Name"]);
        Assert.Null(changes[0].After!["Name"]);
        Assert.Equal(["Name"], changes[0].Changed!);
    }

    [Fact]
    public void A_state_this_version_does_not_know_reads_as_a_change_and_loses_nothing_else()
    {
        var changes = AuditChange.ReadAll("""[{"entity":"User","key":"7","state":"Merged","before":null,"after":{"Name":"Нова"},"changed":null},{"entity":"User","key":"8","state":"Added","before":null,"after":null,"changed":null}]""");

        Assert.Equal([AuditChangeState.Modified, AuditChangeState.Added], changes.Select(static c => c.State));
        Assert.Equal("Нова", changes[0].After!["Name"]);
    }

    [Fact]
    public void A_record_is_written_with_the_names_of_the_states()
    {
        var name = new Dictionary<string, string?>(StringComparer.Ordinal) { ["Name"] = "Відділ" };
        var cleared = new Dictionary<string, string?>(StringComparer.Ordinal) { ["Name"] = null };
        AuditChange[] changes =
        [
            new("UnitType", "7", AuditChangeState.Modified, name, cleared, ["Name"]),
            new("UnitType", "8", AuditChangeState.Added, null, name, null),
            new("UnitType", "9", AuditChangeState.Deleted, name, null, null),
        ];

        Assert.Equal(
            """[{"entity":"UnitType","key":"7","state":"Modified","before":{"Name":"Відділ"},"after":{"Name":null},"changed":["Name"]},{"entity":"UnitType","key":"8","state":"Added","before":null,"after":{"Name":"Відділ"},"changed":null},{"entity":"UnitType","key":"9","state":"Deleted","before":{"Name":"Відділ"},"after":null,"changed":null}]""",
            AuditChanges.Write(changes));

        // A record that is too long says where it was cut.
        var endless = new Dictionary<string, string?>(StringComparer.Ordinal) { ["Name"] = new string('x', AuditChanges.MaxLength) };
        Assert.EndsWith(
            """,{"entity":"…","key":null,"state":"Truncated","before":null,"after":null,"changed":null}]""",
            AuditChanges.Write([new AuditChange("UnitType", "7", AuditChangeState.Added, null, endless, null)]),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The record of the only audit entry of a database.
    /// </summary>
    /// <param name="context">The database.</param>
    /// <returns>The changes.</returns>
    private static async Task<IReadOnlyList<AuditChange>> ChangesAsync(DbContext context)
    {
        var entries = await context.Set<ODC.Platform.Shared.Domain.Audit.AuditEntry>().AsNoTracking().ToListAsync(Token);
        return AuditChange.ReadAll(Assert.Single(entries).Changes);
    }

    /// <summary>
    /// Adds an account outside any command.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <returns>The account.</returns>
    private async Task<Guid> AddAsync(string email)
    {
        var user = new User(email, "Петренко", "Іван", null);
        _db.Users.Add(user);
        await _db.SaveChangesAsync(Token);
        return user.Id;
    }

    /// <summary>
    /// Changes an account with an entry and loses the race to another request.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>A task.</returns>
    private async Task LoseAsync(Guid id)
    {
        var user = await _db.Users.SingleAsync(u => u.Id == id, Token);
        _logger.Add("document.signed", "User", id.ToString(), "Перша спроба");
        user.UpdatePersonalData("Петренко", "Програно", null, null);
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        var other = Guid.NewGuid().ToString();
        await _db.Database.ExecuteSqlAsync($"UPDATE users SET concurrency_stamp = {other} WHERE id = {id}", Token);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => _db.SaveChangesAsync(Token));
    }

    /// <summary>
    /// The signed-in user of the actions.
    /// </summary>
    /// <param name="isSignedIn">Whether somebody is signed in.</param>
    private sealed class Actor(bool isSignedIn = true) : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => isSignedIn;

        /// <inheritdoc />
        public Guid? Id { get; } = isSignedIn ? Guid.NewGuid() : null;

        /// <inheritdoc />
        public string? DisplayName => isSignedIn ? "Петренко Іван" : null;

        /// <inheritdoc />
        public string? IpAddress => "203.0.113.7";

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }
}
