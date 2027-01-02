using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.News.Domain;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Documents.Composition.Options;
using ODC.Modules.Documents.Documents.Contracts.Options;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Modules.Documents.Documents.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Modules.Notifications.Push.Options;
using ODC.Modules.Notifications.Telegram.Options;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Infrastructure.Text;
using ODC.Platform.Messaging;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Events;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Testing.Cabinet;

/// <summary>
/// A cabinet with two organizations, A (with a nested subsidiary S) and B, and the services as seen by one of its users.
/// Accounts, roles and unit types live in <see cref="Master"/>; the structure, members with their positions and everything
/// the organizations do in <see cref="Db"/> (the organizations' database), as in production.
/// </summary>
internal sealed class TwoOrganizations : IDisposable
{
    /// <summary>
    /// The events of the entities <see cref="Master"/> deleted.
    /// </summary>
    private readonly DeletedEntityEvents _deleted = new();

    /// <summary>
    /// Where the long files are made.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="TwoOrganizations"/> class on the PostgreSQL test databases of a
    /// test class (<see cref="PostgresDatabase"/>, emptied first).
    /// </summary>
    /// <param name="master">The options of the master database.</param>
    /// <param name="organization">The options of the organizations' database.</param>
    public TwoOrganizations(DbContextOptions<MasterDbContext> master, DbContextOptions<OrganizationDbContext> organization)
    {
        Db = new OrganizationDbContext(organization);

        // The organization's copies of the accounts follow the accounts, as MemberSync does in production (a change of
        // only the last sign-in, written later there, is not copied here).
        Master = new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(master)
            .AddInterceptors(new MemberSync((profiles, _, cancellationToken) => MemberSync.CopyAsync(Db, profiles, cancellationToken), null), _deleted)
            .Options);

        OrganizationType = new UnitType("ORGANIZATION", "Організація", isOrganization: true);
        DivisionType = new UnitType("DIVISION", "Відділ", isOrganization: false);
        Master.UnitTypes.AddRange(OrganizationType, DivisionType);

        A = Unit("A", OrganizationType, null);
        AHr = Unit("A-HR", DivisionType, A);
        S = Unit("S", OrganizationType, A);
        SDev = Unit("S-DEV", DivisionType, S);
        B = Unit("B", OrganizationType, null);
        BProj = Unit("B-PROJ", DivisionType, B);

        // The registry of the master database (the tests keep both organizations in one database).
        // Both have the latest schema: work across organizations skips a database that has not.
        var registered = new[] { new Organization(A.Id, A.Code, A.Name, "odc_tests_org_a"), new Organization(B.Id, B.Code, B.Name, "odc_tests_org_b") };
        foreach (var registry in registered)
        {
            registry.Migrated(OrganizationDatabaseAdmin.LatestMigration(), DateTimeOffset.UtcNow);
        }

        Master.Organizations.AddRange(registered);

        Hr = Role(SystemRoles.HrSpecialist, Permissions.Users.View, Permissions.Users.Manage, Permissions.Users.Import, Permissions.Users.Export, Permissions.Users.Security, Permissions.Documents.View, Permissions.Chats.Use);
        Employee = Role(SystemRoles.Employee, Permissions.Documents.View, Permissions.Chats.Use);
        Steward = Role("steward", Permissions.Structure.View, Permissions.Structure.Manage, Permissions.News.Manage, Permissions.Documents.View);
        Administrator = Role(SystemRoles.Administrator);
        HelpDesk = Role("help-desk", Permissions.Tickets.Manage, Permissions.Documents.View);

        // The HR specialist of A is also an ordinary employee of B: users.* must apply only in A.
        HrA = Person("hr.a@example.com", (AHr, Hr, true), (BProj, Employee, false));
        EmployeeA = Person("employee.a@example.com", (AHr, Employee, true));
        EmployeeS = Person("employee.s@example.com", (SDev, Employee, true));
        EmployeeB = Person("employee.b@example.com", (BProj, Employee, true));
        Shared = Person("shared@example.com", (AHr, Employee, false), (BProj, Employee, true));
        StewardA = Person("steward.a@example.com", (AHr, Steward, true));
        Admin = Person("admin@example.com", (A, Administrator, true));
        HelpDeskB = Person("help.b@example.com", (BProj, HelpDesk, true));

        // The members first: saving the accounts copies them into the organizations' database.
        Db.SaveChanges();
        Master.SaveChanges();
    }

    /// <summary>Gets the master database (accounts, roles, unit types, requests, images).</summary>
    public MasterDbContext Master { get; }

    /// <summary>Gets the organizations' database (structure, members, documents, news, chats, notifications).</summary>
    public OrganizationDbContext Db { get; }

    /// <summary>Gets the organization type.</summary>
    public UnitType OrganizationType { get; }

    /// <summary>Gets the ordinary unit type.</summary>
    public UnitType DivisionType { get; }

    /// <summary>Gets organization A.</summary>
    public OrganizationUnit A { get; }

    /// <summary>Gets the HR division of A.</summary>
    public OrganizationUnit AHr { get; }

    /// <summary>Gets the subsidiary S nested in A.</summary>
    public OrganizationUnit S { get; }

    /// <summary>Gets a division of S.</summary>
    public OrganizationUnit SDev { get; }

    /// <summary>Gets organization B.</summary>
    public OrganizationUnit B { get; }

    /// <summary>Gets the projects division of B.</summary>
    public OrganizationUnit BProj { get; }

    /// <summary>Gets the HR role.</summary>
    public Role Hr { get; }

    /// <summary>Gets the employee role.</summary>
    public Role Employee { get; }

    /// <summary>Gets a role that manages the structure and the cabinet's news.</summary>
    public Role Steward { get; }

    /// <summary>Gets the system administrator role.</summary>
    public Role Administrator { get; }

    /// <summary>Gets a role that handles requests.</summary>
    public Role HelpDesk { get; }

    /// <summary>Gets the HR specialist of A (also an employee of B).</summary>
    public User HrA { get; }

    /// <summary>Gets an employee of A.</summary>
    public User EmployeeA { get; }

    /// <summary>Gets an employee of the subsidiary S.</summary>
    public User EmployeeS { get; }

    /// <summary>Gets an employee of B.</summary>
    public User EmployeeB { get; }

    /// <summary>Gets an employee of both A and B (main position in B).</summary>
    public User Shared { get; }

    /// <summary>Gets the structure manager of A, who also writes the cabinet's news.</summary>
    public User StewardA { get; }

    /// <summary>Gets the system administrator.</summary>
    public User Admin { get; }

    /// <summary>Gets the person who handles requests (in B).</summary>
    public User HelpDeskB { get; }

    /// <summary>Gets the image storage shared by the services.</summary>
    public MemoryMediaStorage Storage { get; } = new();

    /// <summary>
    /// Gets the private file storage of the chat attachments.
    /// </summary>
    public MemoryFileStorage Files { get; } = new();

    /// <summary>
    /// Gets the disk of the attachments (with room until a test fills it).
    /// </summary>
    public ScriptedStorageSpace Space { get; } = new();

    /// <summary>
    /// Gets where a long file is made: a folder that goes away with the cabinet.
    /// </summary>
    public BlobStores Blobs => field ??= new BlobStores(Options.Create(new StorageOptions { PrivateRoot = _folder.Path }), Options.Create(new S3Options()), _folder.Environment);

    /// <summary>
    /// Gets the chat changes sent to the members' pages.
    /// </summary>
    public RecordedChatEvents ChatEvents { get; } = new();

    /// <summary>
    /// Gets the notifications sent to the recipients' pages.
    /// </summary>
    public RecordedNotificationEvents NotificationEvents { get; } = new();

    /// <summary>
    /// Gets the e-mails put into the outbox.
    /// </summary>
    public RecordedEmails Emails { get; } = new();

    /// <summary>Gets or sets the rows the fake spreadsheet returns.</summary>
    public IReadOnlyList<UserSheetRow> SheetRows { get; set; } = [];

    /// <summary>Gets or sets why the fake spreadsheet refuses the file instead of returning the rows (a damaged file).</summary>
    public Exception? SheetError { get; set; }

    /// <inheritdoc />
    public void Dispose()
    {
        Master.Dispose();
        Db.Dispose();
        _folder.Dispose();
    }

    /// <summary>
    /// Builds the services as seen by a user holding exactly the given permissions, whatever their positions say (a
    /// guest's powers, a person who left).
    /// </summary>
    /// <param name="user">The current user.</param>
    /// <param name="permissions">The permissions.</param>
    /// <param name="configure">Replaces further services after the defaults.</param>
    /// <returns>The services.</returns>
    public Services As(User user, IReadOnlyCollection<string> permissions, Action<IServiceCollection>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        return As(user, services =>
        {
            services.AddSingleton<ICurrentUser>(new FakeCurrentUser(user.Id, permissions.ToHashSet(StringComparer.Ordinal)));
            configure?.Invoke(services);
        });
    }

    /// <summary>
    /// Builds the services as seen by a user with the effective permissions of their roles.
    /// </summary>
    /// <param name="user">The current user.</param>
    /// <param name="configure">Replaces services after the defaults (e.g. a scriptable identity service).</param>
    /// <returns>The services.</returns>
    public Services As(User user, Action<IServiceCollection>? configure = null)
    {
        var permissions = Task.Run(() => new PermissionResolver(Db, new Catalog(Master)).GetEffectivePermissionsAsync(user.Id, CancellationToken.None)).GetAwaiter().GetResult();
        var services = new ServiceCollection()
            .AddLogging(FileLogProvider.AddTo)
            .AddApplication();

        // Options bound to a section of the settings read the configuration: the tests have none, so every default stands.
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());

        // The infrastructure of production (AddInfrastructure) is replaced by the shared in-memory database and fakes.
        services.AddSingleton(Master);
        services.AddSingleton(Db);

        // The request works in organization A (the tests keep every organization in one database).
        var organization = new OrganizationContext();
        organization.Enter(new Organization(A.Id, A.Code, A.Name, "odc_tests_org_a"), OrganizationAccess.Member);
        services.AddSingleton(organization);
        services.AddMemoryCache();
        services.AddSingleton<AccessCache>();
        services.AddSingleton<Memberships>();
        services.AddSingleton<IAccountPermissions>(static provider => new ResolvedPermissions(provider.GetRequiredService<IPermissionResolver>()));
        services.AddSingleton<ExternalParticipants>();
        services.AddSingleton<IAcrossOrganizations>(static provider => new SingleOrganization(provider));
        services.AddSingleton<OrganizationRegistry>();
        services.AddSingleton<OrganizationSchema>();
        services.AddSingleton<OrganizationScopes>();
        services.AddSingleton<PlatformAdministrators>();
        services.AddSingleton<IOrganizationProvisioning>(new FakeProvisioning(Db));
        services.AddSingleton<DeliveredMessage>();
        services.AddSingleton<IDomainEventSource>(Master);
        services.AddSingleton<IDomainEventSource>(Db);
        services.AddSingleton<IDomainEventSource>(_deleted);
        services.AddSingleton<ICurrentUser>(new FakeCurrentUser(user.Id, permissions));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IImageProcessor, FakeImageProcessor>();
        services.AddSingleton<IMediaStorage>(Storage);
        services.AddSingleton<IFileStorage>(Files);
        services.AddSingleton<IStorageSpace>(Space);
        services.AddSingleton(Blobs);
        services.AddSingleton<IChatEvents>(ChatEvents);
        services.AddSingleton<INotificationEvents>(NotificationEvents);
        services.AddSingleton<IEmailOutbox>(Emails);
        services.AddSingleton<IIdentityService>(new FakeIdentity(Master));
        services.AddSingleton<IStepUp, ScriptedStepUp>();
        services.AddSingleton<SignInGuardStore>();
        services.AddSingleton(Options.Create(new DocumentRateLimitOptions()));
        services.AddSingleton(Options.Create(new RateLimitOptions()));
        services.AddSingleton(Options.Create(new ConversionOptions()));
        services.AddSingleton(Options.Create(new ExternalSigningOptions()));
        services.AddSingleton(Options.Create(new ExternalRateLimitOptions()));
        services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();
        services.AddSingleton(Options.Create(new ContractOptions()));
        services.AddSingleton<AccountAddresses>();
        services.AddSingleton<DirectoryAccounts>();
        services.AddSingleton<SignInStandings>();
        services.AddHttpContextAccessor();
        services.AddSingleton<FreshSignIns>();
        services.AddSingleton<AccountSaves>();
        services.AddSingleton<Microsoft.AspNetCore.Identity.ILookupNormalizer, EmailLookupNormalizer>();
        services.AddSingleton<IUserSpreadsheet>(new FakeSpreadsheet(this));
        services.AddSingleton<IAuditLogger, FakeAudit>();
        services.AddSingleton<IMarkdownRenderer, FakeMarkdown>();
        services.AddSingleton<IRichTextSanitizer, RichTextSanitizer>();
        services.AddSingleton(SharedWordForms.Instance);

        // The exports write real files: a fake would hide a value the report service does not take.
        services.AddReporting();
        services.AddSingleton(Options.Create(new EmailOptions { SiteUrl = "https://odc.test/" }));

        // The default signing settings (their validation in production needs the host's environment): a departure
        // reaches the life of the signing tool's copies too.
        services.AddSingleton(Options.Create(new SigningOptions()));

        // Every notification asks its channels whether they are on: these two are not until a test turns them on.
        services.AddSingleton(Options.Create(new PushOptions()));
        services.AddSingleton(Options.Create(new TelegramOptions()));
        configure?.Invoke(services);

        var provider = services.BuildServiceProvider();
        return new Services(provider);
    }

    /// <summary>
    /// The current positions of a person (the organizations' database).
    /// </summary>
    /// <param name="user">The person.</param>
    /// <returns>The positions.</returns>
    public List<StaffPosition> PositionsOf(User user) => [.. Db.StaffPositions.Where(p => p.UserId == user.Id)];

    /// <summary>
    /// Adds a role and saves it.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The role.</returns>
    public Role AddRole(string code, params string[] permissions)
    {
        var role = Role(code, permissions);
        Master.SaveChanges();
        return role;
    }

    /// <summary>
    /// Adds a person with positions and saves them.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <param name="positions">The positions: unit, role, main position flag.</param>
    /// <returns>The user.</returns>
    public User AddPerson(string email, params (OrganizationUnit Unit, Role Role, bool IsPrimary)[] positions)
    {
        var user = Person(email, positions);
        Db.SaveChanges();
        Master.SaveChanges();
        return user;
    }

    /// <summary>
    /// Records in the master database that a person also works in another organization (whose positions live in a
    /// database of its own, so this one does not see them).
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="organizationId">The other organization.</param>
    public void WorksElsewhere(User user, Guid organizationId)
    {
        Master.Memberships.Add(new Membership(user.Id, organizationId, DateTimeOffset.UtcNow));
        Master.SaveChanges();
    }

    /// <summary>
    /// Adds a published article of the cabinet's news.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns>The article.</returns>
    public NewsArticle News(string title)
    {
        var article = new NewsArticle(Guid.NewGuid().ToString("N"), title, "Анонс", "<p>Текст</p>", NewsBodyFormat.Html, NewsCategories.Feature, Admin.Id);
        article.Publish(DateTimeOffset.UtcNow);
        Master.NewsArticles.Add(article);
        Master.SaveChanges();
        return article;
    }

    /// <summary>
    /// Adds a unit.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="type">The type.</param>
    /// <param name="parent">The parent.</param>
    /// <returns>The unit.</returns>
    private OrganizationUnit Unit(string code, UnitType type, OrganizationUnit? parent)
    {
        var unit = new OrganizationUnit(code, $"Підрозділ {code}", type.Id, parent?.Id);
        Db.OrganizationUnits.Add(unit);
        return unit;
    }

    /// <summary>
    /// Adds a role.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="permissions">The permissions.</param>
    /// <returns>The role.</returns>
    private Role Role(string code, params string[] permissions)
    {
        var role = new Role(code, code, null, isSystem: false);
        role.SetPermissions(permissions);
        Master.Roles.Add(role);
        return role;
    }

    /// <summary>
    /// Adds a user with positions.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <param name="positions">The positions: unit, role, main position flag.</param>
    /// <returns>The user.</returns>
    private User Person(string email, params (OrganizationUnit Unit, Role Role, bool IsPrimary)[] positions)
    {
        var user = new User(email, "Тест", email.Split('@')[0], null) { NormalizedEmail = email.ToUpperInvariant() };
        user.SetTaxNumber(TestTaxNumbers.Next());
        Master.Users.Add(user);
        var member = new Member(MemberProfile.Of(user));
        member.SetPositions(positions.Select(static p => (p.Unit.Id, p.Role.Id, (string?)null, p.IsPrimary)));
        Db.Members.Add(member);
        return user;
    }

    /// <summary>
    /// The services of one user, resolved from a container built like production's (handlers wrapped in the pipeline).
    /// </summary>
    /// <param name="provider">The container.</param>
    internal sealed class Services(IServiceProvider provider)
    {
        /// <summary>Gets the access scope.</summary>
        public IAccessScope Scope => provider.GetRequiredService<IAccessScope>();

        /// <summary>Gets the chat slices as this user calls them.</summary>
        public ChatClient Chats => new(this);

        /// <summary>
        /// Resolves a service of the container (a request scope of the user).
        /// </summary>
        /// <typeparam name="T">The service type.</typeparam>
        /// <returns>The service.</returns>
        public T Get<T>()
            where T : notnull
            => provider.GetRequiredService<T>();

        /// <summary>
        /// Sends a request through its handler and the pipeline, as an endpoint would.
        /// </summary>
        /// <typeparam name="TResponse">The answer type.</typeparam>
        /// <param name="request">The request.</param>
        /// <returns>The answer.</returns>
        public Task<TResponse> SendAsync<TResponse>(IRequest<TResponse> request)
        {
            ArgumentNullException.ThrowIfNull(request);
            var contract = typeof(IRequestHandler<,>).MakeGenericType(request.GetType(), typeof(TResponse));
            var handler = provider.GetRequiredService(contract);
            return (Task<TResponse>)contract.GetMethod(nameof(IRequestHandler<,>.HandleAsync))!.Invoke(handler, [request, CancellationToken.None])!;
        }
    }

    /// <summary>
    /// An in-memory image storage.
    /// </summary>
    internal sealed class MemoryMediaStorage : IMediaStorage
    {
        /// <summary>
        /// Gets the stored images.
        /// </summary>
        public HashSet<Guid> Stored { get; } = [];

        /// <inheritdoc />
        public Task SaveAsync(Guid id, ProcessedImage image, CancellationToken cancellationToken)
        {
            Stored.Add(id);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<Stream?> OpenReadAsync(Guid id, bool thumbnail, CancellationToken cancellationToken)
            => Task.FromResult<Stream?>(Stored.Contains(id) ? new MemoryStream([1]) : null);

        /// <inheritdoc />
        public void Delete(Guid id) => Stored.Remove(id);

        /// <inheritdoc />
        public IAsyncEnumerable<ListedImage> ListAsync(Guid? after, CancellationToken cancellationToken)
        {
            // A copy: the caller deletes while it reads.
            ListedImage[] listed = [.. Stored.Order().Where(id => after is not { } seen || id > seen).Select(static id => new ListedImage(id, DateTimeOffset.UnixEpoch))];
            return listed.ToAsyncEnumerable();
        }
    }

    /// <summary>
    /// Keeps chat files in memory.
    /// </summary>
    internal sealed class MemoryFileStorage : IFileStorage
    {
        /// <summary>
        /// Gets the stored files by key.
        /// </summary>
        public Dictionary<string, byte[]> Stored { get; } = [];

        /// <inheritdoc />
        public async Task<StoredBlob> SaveAsync(Stream content, string category, long maxSize, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            var key = $"{category}/{Guid.NewGuid():N}";
            Stored[key] = buffer.ToArray();
            return new StoredBlob(key, buffer.Length, "sha");
        }

        /// <inheritdoc />
        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
            => Task.FromResult<Stream>(new MemoryStream(Stored[storageKey]));

        /// <inheritdoc />
        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            Stored.Remove(storageKey);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public IAsyncEnumerable<ListedFile> ListAsync(string category, string? after, CancellationToken cancellationToken)
        {
            // A copy: the caller deletes while it reads.
            ListedFile[] listed =
            [
                .. Stored.Keys
                    .Where(key => key.StartsWith(category + "/", StringComparison.Ordinal) && string.CompareOrdinal(key, after) > 0)
                    .Order(StringComparer.Ordinal)
                    .Select(static key => new ListedFile(key, DateTimeOffset.UnixEpoch)),
            ];
            return listed.ToAsyncEnumerable();
        }
    }

    /// <summary>
    /// A disk with room for attachments until a test fills it.
    /// </summary>
    internal sealed class ScriptedStorageSpace : IStorageSpace
    {
        /// <summary>
        /// Gets or sets a value indicating whether the disk is almost full.
        /// </summary>
        public bool IsLow { get; set; }

        /// <inheritdoc />
        public bool HasRoomFor(long size) => !IsLow;
    }

    /// <summary>
    /// Records the chat changes sent to the members' pages.
    /// </summary>
    internal sealed class RecordedChatEvents : IChatEvents
    {
        /// <summary>
        /// Gets the delivered messages with their recipients.
        /// </summary>
        public List<(IReadOnlyCollection<Guid> Recipients, ChatMessageDto Message)> Added { get; } = [];

        /// <summary>
        /// Gets the chats removed for some people.
        /// </summary>
        public List<(IReadOnlyCollection<Guid> Recipients, Guid ChatId)> Removed { get; } = [];

        /// <summary>
        /// Gets the chats whose history people cleared for themselves.
        /// </summary>
        public List<(IReadOnlyCollection<Guid> Recipients, Guid ChatId)> Cleared { get; } = [];

        /// <inheritdoc />
        public void MessageAdded(IReadOnlyCollection<Guid> recipients, ChatMessageDto message) => Added.Add((recipients, message));

        /// <inheritdoc />
        public void MessageChanged(IReadOnlyCollection<Guid> recipients, ChatMessageDto message)
        {
        }

        /// <inheritdoc />
        public void ChatChanged(IReadOnlyCollection<Guid> recipients, Guid chatId)
        {
        }

        /// <inheritdoc />
        public void ChatRemoved(IReadOnlyCollection<Guid> recipients, Guid chatId) => Removed.Add((recipients, chatId));

        /// <inheritdoc />
        public void HistoryCleared(IReadOnlyCollection<Guid> recipients, Guid chatId) => Cleared.Add((recipients, chatId));

        /// <inheritdoc />
        public void Read(IReadOnlyCollection<Guid> recipients, Guid chatId, Guid userId, long sequence)
        {
        }
    }

    /// <summary>
    /// Records the e-mails instead of sending them. A test whose units of work save several times tells it of every
    /// save (<see cref="Saved"/>): like the real outbox, it then never takes a saved e-mail back.
    /// </summary>
    /// <param name="sent">The list the e-mails go to (a list of its own when not given).</param>
    internal sealed class RecordedEmails(List<EmailMessage>? sent = null) : IEmailOutbox
    {
        /// <summary>
        /// The e-mails <see cref="Enqueue"/> added since the last <see cref="Discard"/>.
        /// </summary>
        private readonly List<EmailMessage> _enqueued = [];

        /// <summary>
        /// Gets the queued e-mails.
        /// </summary>
        public List<EmailMessage> Sent { get; } = sent ?? [];

        /// <inheritdoc />
        public bool IsEnabled => true;

        /// <inheritdoc />
        public void Enqueue(EmailMessage message)
        {
            Sent.Add(message);
            _enqueued.Add(message);
        }

        /// <inheritdoc />
        public void Discard()
        {
            foreach (var message in _enqueued)
            {
                Sent.Remove(message);
            }

            _enqueued.Clear();
        }

        /// <summary>
        /// The unit of work was saved with its e-mails: no <see cref="Discard"/> takes them back.
        /// </summary>
        public void Saved() => _enqueued.Clear();

        /// <inheritdoc />
        public Task SendAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken)
        {
            Sent.AddRange(messages);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Records the notifications sent to the recipients' pages.
    /// </summary>
    internal sealed class RecordedNotificationEvents : INotificationEvents
    {
        /// <summary>
        /// Gets the delivered notifications with their recipients and unread counts.
        /// </summary>
        public List<(Guid UserId, NotificationDto Notification, int UnreadCount)> Received { get; } = [];

        /// <summary>
        /// Gets the unread counts sent after reading or deleting.
        /// </summary>
        public List<(Guid UserId, int UnreadCount)> Changed { get; } = [];

        /// <inheritdoc />
        void INotificationEvents.Received(Guid userId, NotificationDto notification, int unreadCount) => Received.Add((userId, notification, unreadCount));

        /// <inheritdoc />
        void INotificationEvents.Changed(Guid userId, int unreadCount) => Changed.Add((userId, unreadCount));
    }

    /// <summary>
    /// Keeps the events of the entities a save deletes, which the context no longer tracks afterwards (production's outbox
    /// interceptor writes them in that very save).
    /// </summary>
    private sealed class DeletedEntityEvents : SaveChangesInterceptor, IDomainEventSource
    {
        /// <summary>
        /// The events not delivered yet.
        /// </summary>
        private readonly List<IDomainEvent> _events = [];

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(eventData);
            foreach (var entry in eventData.Context!.ChangeTracker.Entries<Entity>().Where(static e => e.State == EntityState.Deleted))
            {
                _events.AddRange(entry.Entity.TakeDomainEvents());
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        /// <inheritdoc />
        public IReadOnlyList<IDomainEvent> TakeDomainEvents()
        {
            var events = _events.ToArray();
            _events.Clear();
            return events;
        }
    }

    /// <summary>
    /// A fixed current user.
    /// </summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="permissions">The effective permissions.</param>
    private sealed class FakeCurrentUser(Guid id, IReadOnlySet<string> permissions) : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => true;

        /// <inheritdoc />
        public Guid? Id => id;

        /// <inheritdoc />
        public string? DisplayName => "Тест";

        /// <inheritdoc />
        public string? IpAddress => null;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions => permissions;

        /// <inheritdoc />
        public bool Has(string permission) => permissions.Contains(permission);
    }

    /// <summary>
    /// Identity operations that only save the context.
    /// </summary>
    /// <param name="db">The master database.</param>
    private sealed class FakeIdentity(MasterDbContext db) : IIdentityService
    {
        /// <inheritdoc />
        public async Task<Result> CreateAsync(User user)
        {
            user.NormalizedEmail = user.Email!.ToUpperInvariant();
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return Result.Success();
        }

        /// <inheritdoc />
        public async Task<Result> UpdateAsync(User user)
        {
            await db.SaveChangesAsync();
            return Result.Success();
        }

        /// <inheritdoc />
        public async Task<Result> UpdateAsync(User user, Func<Task<Result>> change)
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            var decided = await change();
            if (!decided.IsSuccess)
            {
                return decided;
            }

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return Result.Success();
        }

        /// <inheritdoc />
        public Task<Result> UpdateAndEndSessionsAsync(User user, Func<Task<Result>> change) => UpdateAsync(user, change);

        /// <inheritdoc />
        public Task<Result> RemovePasswordAsync(User user)
        {
            user.PasswordHash = null;
            return Task.FromResult(Result.Success());
        }

        /// <inheritdoc />
        public Task<Result> ChangePasswordAsync(User user, string currentPassword, string newPassword, Action? saving = null) => Task.FromResult(Result.Success());

        /// <inheritdoc />
        public Task<Result> ResetAuthenticatorAsync(User user) => Task.FromResult(Result.Success());

        /// <inheritdoc />
        public Task InvalidateSessionsAsync(User user) => Task.CompletedTask;

        /// <inheritdoc />
        public Task EndOtherSessionsAsync(User user) => Task.CompletedTask;

        /// <inheritdoc />
        public Task<bool> VerifyAuthenticatorCodeAsync(User user, string code) => Task.FromResult(false);

        /// <inheritdoc />
        public Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(User user, Action? saving = null) => Task.FromResult<IReadOnlyList<string>>([]);

        /// <inheritdoc />
        public Task<bool> UseRecoveryCodeAsync(User user, string code, Action? saving = null) => Task.FromResult(false);

        /// <inheritdoc />
        public string NewAuthenticatorKey() => "JBSWY3DPEHPK3PXP";

        /// <inheritdoc />
        public Task<(AuthenticatorReplacementOutcome Outcome, IReadOnlyList<string> RecoveryCodes)> ReplaceAuthenticatorAsync(User user, AuthenticatorReplacement replacement, Action? saving = null)
            => Task.FromResult<(AuthenticatorReplacementOutcome, IReadOnlyList<string>)>((AuthenticatorReplacementOutcome.WrongCode, []));

        /// <inheritdoc />
        public Task<int> CountRecoveryCodesAsync(User user) => Task.FromResult(0);

        /// <inheritdoc />
        public Task UnlockAsync(User user) => Task.CompletedTask;
    }

    /// <summary>
    /// A spreadsheet that returns the rows set by the test.
    /// </summary>
    /// <param name="world">The test cabinet.</param>
    private sealed class FakeSpreadsheet(TwoOrganizations world) : IUserSpreadsheet
    {
        /// <inheritdoc />
        public Task<Result<IReadOnlyList<UserSheetRow>>> ReadAsync(Stream content, long length, SpreadsheetFormat format, CancellationToken cancellationToken)
            => Task.FromResult(world.SheetError is { } error ? Error.Validation(error.Message) : Result<IReadOnlyList<UserSheetRow>>.Success(world.SheetRows));
    }

    /// <summary>
    /// An audit logger that records nothing.
    /// </summary>
    private sealed class FakeAudit : IAuditLogger
    {
        /// <inheritdoc />
        public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either)
        {
        }

        /// <inheritdoc />
        public void AddFor(string action, Guid userId, string? userName, string? details = null)
        {
        }

        /// <inheritdoc />
        public void Discard()
        {
        }

        /// <inheritdoc />
        public Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// A Markdown renderer that returns the source.
    /// </summary>
    private sealed class FakeMarkdown : IMarkdownRenderer
    {
        /// <inheritdoc />
        public string ToHtml(string markdown) => markdown;
    }

    /// <summary>
    /// An image processor that accepts any non-empty file as a 100×100 image, except a file starting with 0 (not an
    /// image), 0xBB (the queue is full) or 0xCC (too complex to finish in time).
    /// </summary>
    private sealed class FakeImageProcessor : IImageProcessor
    {
        /// <inheritdoc />
        public async Task<ProcessedImage?> ProcessAsync(Stream source, long length, MediaPurpose purpose, ImageCrop? crop, CancellationToken cancellationToken)
        {
            var first = new byte[1];
            var read = await source.ReadAsync(first, cancellationToken);
            return (read > 0 ? first[0] : 0) switch
            {
                0 => null,
                0xBB => throw new ImageProcessingException("The image queue is full.") { Busy = true },
                0xCC => throw new ImageProcessingException("The image took longer than its deadline.", new OperationCanceledException()),
                _ => new ProcessedImage([1, 2, 3], [1], 100, 100),
            };
        }
    }
}
