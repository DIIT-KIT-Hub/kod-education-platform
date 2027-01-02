using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.Composition.Options;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Documents.Annulment.Options;
using ODC.Modules.Documents.Documents.Contracts.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Modules.Documents.Documents.Import.Options;
using ODC.Modules.Documents.Documents.Options;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Infrastructure.Text;
using ODC.Platform.Infrastructure.Validation;
using ODC.Platform.Messaging;
using ODC.Platform.Modules;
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
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The <see cref="TwoOrganizations"/> cabinet extended for the document slices: people who author, sign, view and manage
/// documents, a manual clock, a content-addressed file storage with real SHA-256 digests, a scripted signature inspector,
/// a recorded audit log and a counter for registration numbers.
/// </summary>
internal sealed class DocumentWorld : IDisposable
{
    /// <summary>
    /// The moment the clock starts at (a Wednesday in October, Kyiv time 13:00).
    /// </summary>
    public static readonly DateTimeOffset Start = new(2026, 10, 21, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The services built for each user.
    /// </summary>
    private readonly Dictionary<Guid, Session> _sessions = [];

    /// <summary>
    /// The options of the master database as the test class gave them (without the world's own interceptors).
    /// </summary>
    private readonly DbContextOptions<MasterDbContext> _masterOptions;

    /// <summary>
    /// The master contexts of the sessions that work on an organization context of their own (disposed with the world).
    /// </summary>
    private readonly List<MasterDbContext> _ownMasters = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentWorld"/> class.
    /// </summary>
    /// <param name="master">The options of the master database (a PostgreSQL test database).</param>
    /// <param name="organization">The options of the organizations' database (a PostgreSQL test database).</param>
    public DocumentWorld(DbContextOptions<MasterDbContext> master, DbContextOptions<OrganizationDbContext> organization)
    {
        _masterOptions = master;
        Files = new HashingFileStorage(Clock);
        World = new TwoOrganizations(master, organization);
        Clerk = Role("clerk", Permissions.Documents.View, Permissions.Documents.Create, Permissions.Documents.Sign);
        Registrar = Role("registrar", Permissions.Documents.View, Permissions.Documents.ViewOrganization, Permissions.Documents.Create, Permissions.Documents.Sign, Permissions.Documents.Manage, Permissions.Documents.ManageRoutes, Permissions.Documents.ManageTypes, Permissions.Documents.Register, Permissions.Documents.ManageJournals, Permissions.Counterparties.Manage, Permissions.Documents.Import);
        Desk = Role("desk", Permissions.Documents.View, Permissions.Documents.Register);
        UnitViewer = Role("unit-viewer", Permissions.Documents.View, Permissions.Documents.ViewUnit);
        Auditor = Role("auditor", Permissions.Documents.View, Permissions.Documents.ViewAll);
        Reader = Role("reader", Permissions.Documents.View);
        Outsider = Role("outsider", Permissions.Structure.View);
        Tool = Role("tool", Permissions.Signing.Use);

        AuthorA = Person("author.a@example.com", "Автор", "Анна", World.AHr, Clerk, save: false);
        SignerA = Person("signer.a@example.com", "Бондар", "Богдан", World.AHr, Clerk, save: false);
        SignerA2 = Person("signer.a2@example.com", "Василенко", "Віра", World.A, Clerk, save: false);
        SignerS = Person("signer.s@example.com", "Гончар", "Галина", World.SDev, Clerk, save: false);
        SignerB = Person("signer.b@example.com", "Давиденко", "Денис", World.BProj, Clerk, save: false);
        RegistrarA = Person("registrar.a@example.com", "Єременко", "Євген", World.A, Registrar, save: false);
        UnitViewerHr = Person("viewer.hr@example.com", "Жук", "Жанна", World.AHr, UnitViewer, save: false);
        AuditorB = Person("auditor.b@example.com", "Зайченко", "Зоя", World.BProj, Auditor, save: false);
        ReaderA = Person("reader.a@example.com", "Іваненко", "Ірина", World.AHr, Reader, save: false);
        OutsiderA = Person("outsider.a@example.com", "Коваль", "Кирило", World.AHr, Outsider, save: false);
        ToolUser = Person("tool@example.com", "Литвин", "Леся", World.AHr, Tool, save: false);
        Db.SaveChanges();
        World.Master.SaveChanges();
    }

    /// <summary>Gets the underlying cabinet (organizations A with subsidiary S, and B).</summary>
    public TwoOrganizations World { get; }

    /// <summary>Gets the shared organizations' database.</summary>
    public OrganizationDbContext Db => World.Db;

    /// <summary>Gets the role that views, creates and signs documents.</summary>
    public Role Clerk { get; }

    /// <summary>Gets the role that sees the documents of its organization and manages them.</summary>
    public Role Registrar { get; }

    /// <summary>Gets the role that registers documents and sees only its own.</summary>
    public Role Desk { get; }

    /// <summary>Gets the role that sees the documents of its units.</summary>
    public Role UnitViewer { get; }

    /// <summary>Gets the role that sees every document.</summary>
    public Role Auditor { get; }

    /// <summary>Gets the role that sees only its own documents.</summary>
    public Role Reader { get; }

    /// <summary>Gets a role without any document permission.</summary>
    public Role Outsider { get; }

    /// <summary>Gets the role of the file signing tool.</summary>
    public Role Tool { get; }

    /// <summary>Gets an author in the HR division of A.</summary>
    public User AuthorA { get; }

    /// <summary>Gets a signer in the HR division of A.</summary>
    public User SignerA { get; }

    /// <summary>Gets a signer at the top of A.</summary>
    public User SignerA2 { get; }

    /// <summary>Gets a signer in the subsidiary S.</summary>
    public User SignerS { get; }

    /// <summary>Gets a signer in organization B.</summary>
    public User SignerB { get; }

    /// <summary>Gets the document manager of A (sees the organization).</summary>
    public User RegistrarA { get; }

    /// <summary>Gets a viewer of the HR division's documents.</summary>
    public User UnitViewerHr { get; }

    /// <summary>Gets a viewer of every document (works in B).</summary>
    public User AuditorB { get; }

    /// <summary>Gets a user who sees only own documents.</summary>
    public User ReaderA { get; }

    /// <summary>Gets a user without document permissions.</summary>
    public User OutsiderA { get; }

    /// <summary>Gets a user of the file signing tool.</summary>
    public User ToolUser { get; }

    /// <summary>Gets the settings of the evidence records of closed cases (switched off).</summary>
    public PreservationOptions Preservation { get; } = new();

    /// <summary>Gets the settings of the long-term copies of signed documents (switched off).</summary>
    public LongTermCopyOptions LongTermCopies { get; } = new();

    /// <summary>Gets or sets what replaces services of every session built after it is set.</summary>
    public Action<IServiceCollection>? Configure { get; set; }

    /// <summary>Gets the settings of the annulment by agreement.</summary>
    public AnnulmentOptions Annulment { get; } = new();

    /// <summary>Gets the settings of the signing without an account (switched on).</summary>
    public ExternalSigningOptions ExternalSigning { get; } = new() { Enabled = true };

    /// <summary>Gets the limits of the invitations.</summary>
    public ExternalRateLimitOptions ExternalLimits { get; } = new();

    /// <summary>Gets the request of the browser: the visit of an invited person is read from it.</summary>
    public IHttpContextAccessor Requests { get; } = new FixedRequest();

    /// <summary>Gets the clock.</summary>
    public ManualClock Clock { get; } = new(Start);

    /// <summary>Gets the private file storage.</summary>
    public HashingFileStorage Files { get; }

    /// <summary>Gets the malware scanner (none configured until a test turns it on).</summary>
    public ScriptedFileScanner Scanner { get; } = new() { IsConfigured = false };

    /// <summary>Gets the program that makes PDFs of filled templates (none until a test answers for it).</summary>
    public ScriptedConverter Converter { get; } = new();

    /// <summary>Gets the scripted signature inspector.</summary>
    public ScriptedSignatureVerifier Verifier { get; } = new();

    /// <summary>Gets the scripted verifier of signatures made with a certificate issued in the EU.</summary>
    public ScriptedEuropeanSignatureVerifier EuropeanSignatures => field ??= new ScriptedEuropeanSignatureVerifier(Verifier);

    /// <summary>
    /// Gets the inspection of files signed outside the cabinet.
    /// </summary>
    public ScriptedInspector Inspector { get; } = new();

    /// <summary>
    /// Gets the check by the trusted lists of the EU (none configured until a test turns it on).
    /// </summary>
    public ScriptedEuropeanValidator European { get; } = new();

    /// <summary>
    /// Gets the settings of the import, read when a session is built.
    /// </summary>
    public ImportOptions Import { get; } = new();

    /// <summary>Gets the signing settings the handlers read (the quotas of the signed files).</summary>
    public SigningOptions Signing { get; } = new();

    /// <summary>Gets the quotas of the stored files.</summary>
    public StorageQuotaOptions StorageQuotas { get; } = new();

    /// <summary>Gets the limits of sending documents for signing (each user's services count on their own).</summary>
    public DocumentRateLimitOptions RateLimits { get; } = new();

    /// <summary>Gets the permissions of people who work only in an organization outside the tests' database.</summary>
    public Dictionary<Guid, IReadOnlySet<string>> PermissionsElsewhere { get; } = [];

    /// <summary>Gets the audit entries.</summary>
    public RecordedAudit Audit { get; } = new();

    /// <summary>Gets the registration numbers.</summary>
    public CountingNumbers Numbers { get; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether the numbers come from the database, by the template of the document's type, as
    /// in production (set it before the first request).
    /// </summary>
    public bool RealNumbers { get; set; }

    /// <summary>Gets the Data Protection keys every user's services share (the challenges of a taxpayer number).</summary>
    public IDataProtectionProvider DataProtection { get; } = new EphemeralDataProtectionProvider();

    /// <summary>Gets the image processor.</summary>
    public ScriptedImageProcessor Images { get; } = new();

    /// <summary>Gets the notifications sent to the recipients' pages.</summary>
    public TwoOrganizations.RecordedNotificationEvents NotificationEvents => World.NotificationEvents;

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_ownMasters)
        {
            foreach (var master in _ownMasters)
            {
                master.Dispose();
            }

            _ownMasters.Clear();
        }

        World.Dispose();
    }

    /// <summary>
    /// Opens another context on the same in-memory store (optionally with interceptors), e.g. to change rows behind the
    /// back of the shared context.
    /// </summary>
    /// <param name="interceptors">The interceptors.</param>
    /// <returns>The context.</returns>
    public OrganizationDbContext OpenContext(params IInterceptor[] interceptors)
    {
        var options = (DbContextOptions<OrganizationDbContext>)Db.GetService<IDbContextOptions>();
        var builder = new DbContextOptionsBuilder<OrganizationDbContext>(options);
        if (interceptors.Length > 0)
        {
            builder.AddInterceptors(interceptors);
        }

        return new OrganizationDbContext(builder.Options);
    }

    /// <summary>
    /// Opens another context on the same store that loses the answer to a commit and runs the operation again.
    /// </summary>
    /// <param name="lost">The failure.</param>
    /// <returns>The context.</returns>
    public OrganizationDbContext OpenContext(LostCommits lost)
        => new(lost.Retrying((DbContextOptions<OrganizationDbContext>)Db.GetService<IDbContextOptions>()));

    /// <summary>
    /// Builds the services as seen by a user with the effective permissions of their roles.
    /// </summary>
    /// <param name="user">The current user.</param>
    /// <param name="db">The database context the services use (the shared one by default). A context of its own is a
    /// request of its own: the services get a master context of their own too, as a scope does in production.</param>
    /// <param name="permissions">Permissions that replace the effective ones.</param>
    /// <param name="access">Why the user acts in organization A (a guest: a person of another organization or one who
    /// left it).</param>
    /// <returns>The services.</returns>
    public Session As(User? user, OrganizationDbContext? db = null, IReadOnlySet<string>? permissions = null, OrganizationAccess access = OrganizationAccess.Member)
    {
        // The services of a user on the shared context are built once (building them and resolving the permissions
        // costs a database round trip and the reflection of the pipeline).
        var shared = db is null && permissions is null && user is not null && access == OrganizationAccess.Member;
        if (shared && _sessions.TryGetValue(user!.Id, out var cached))
        {
            return cached;
        }

        var session = Build(user, db, permissions, access);
        if (shared)
        {
            _sessions[user!.Id] = session;
        }

        return session;
    }

    /// <summary>
    /// Sets the taxpayer number of an account as an administrator would, and whether the owner bound it to the account
    /// (a signature of the cabinet's challenge: <c>ConfirmTaxNumber</c>), and saves it.
    /// </summary>
    /// <param name="user">The account (tracked by the master context of the world).</param>
    /// <param name="taxNumber">The number, or <see langword="null"/> for none.</param>
    /// <param name="confirmed">Whether it is confirmed.</param>
    public void SetTaxNumber(User user, string? taxNumber, bool confirmed)
    {
        ArgumentNullException.ThrowIfNull(user);
        var account = World.Master.Users.Single(u => u.Id == user.Id);

        // A confirmation gives the account a new concurrency stamp in the database (review R2-W03): read it again.
        World.Master.Entry(account).Reload();
        account.SetTaxNumber(taxNumber);
        World.Master.Entry(account).Property(static u => u.TaxNumberConfirmedAt).CurrentValue = confirmed && taxNumber is not null ? Clock.Now : null;
        World.Master.SaveChanges();
    }

    /// <summary>
    /// Adds a user with one main position and a taxpayer number of their own, confirmed (nobody signs under an
    /// unconfirmed number: <c>SignerTaxNumbers.RequireConfirmedAsync</c>).
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <param name="lastName">The last name.</param>
    /// <param name="firstName">The first name.</param>
    /// <param name="unit">The unit.</param>
    /// <param name="role">The role.</param>
    /// <param name="save">Whether to save at once (the constructor saves everyone together).</param>
    /// <returns>The user.</returns>
    public User Person(string email, string lastName, string firstName, OrganizationUnit unit, Role role, bool save = true)
    {
        var user = new User(email, lastName, firstName, null) { NormalizedEmail = email.ToUpperInvariant() };
        user.SetTaxNumber(TestTaxNumbers.Next());
        World.Master.Users.Add(user);
        World.Master.Entry(user).Property(static u => u.TaxNumberConfirmedAt).CurrentValue = Start;
        var member = new Member(MemberProfile.Of(user));
        member.SetPositions([(unit.Id, role.Id, (string?)null, true)]);
        Db.Members.Add(member);
        if (save)
        {
            Db.SaveChanges();
            World.Master.SaveChanges();
        }

        return user;
    }

    /// <summary>
    /// Builds the services as seen by a user.
    /// </summary>
    /// <param name="user">The current user.</param>
    /// <param name="db">The database context the services use (the shared one by default).</param>
    /// <param name="permissions">Permissions that replace the effective ones.</param>
    /// <param name="access">Why the user acts in organization A.</param>
    /// <returns>The services.</returns>
    private Session Build(User? user, OrganizationDbContext? db, IReadOnlySet<string>? permissions, OrganizationAccess access)
    {
        // Review R7-Y01: a request on an organization context of its own (two requests at the same moment) also gets a
        // master context of its own, as in production, where both contexts are scoped. Sharing the world's master made
        // two such requests read through one context at once (SignerTaxNumbers.RequireAsync), and EF Core refused the
        // second operation now and then.
        var master = db is null ? World.Master : OpenMaster(db);
        db ??= Db;
        permissions ??= user is null
            ? new HashSet<string>()
            : Task.Run(() => new PermissionResolver(Db, new Catalog(World.Master)).GetEffectivePermissionsAsync(user.Id, CancellationToken.None)).GetAwaiter().GetResult();
        var services = new ServiceCollection()
            .AddLogging(FileLogProvider.AddTo)
            .AddApplication();

        // Options bound to a section of the settings read the configuration: the tests have none, so every default stands.
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());

        services.AddSingleton(master);
        services.AddSingleton<SignInStandings>();
        services.AddSingleton<AccountSaves>();
        services.AddSingleton(db);
        services.AddSingleton<IDomainEventSource>(master);
        services.AddSingleton<IDomainEventSource>(db);
        services.AddSingleton<ICurrentUser>(new StaticUser(user?.Id, permissions));
        services.AddSingleton<IStepUp, ScriptedStepUp>();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<IImageProcessor>(Images);
        services.AddSingleton<IMediaStorage>(World.Storage);
        services.AddSingleton<IFileStorage>(Files);
        services.AddSingleton<IFileScanner>(Scanner);
        services.AddSingleton<IStorageSpace>(World.Space);
        services.AddSingleton(Options.Create(StorageQuotas));
        services.AddSingleton<IChatEvents>(World.ChatEvents);
        services.AddSingleton<INotificationEvents>(World.NotificationEvents);
        services.AddSingleton<IEmailOutbox>(World.Emails);
        Audit.Watch(master, db);
        services.AddSingleton<IAuditLogger>(Audit);
        services.AddSingleton<IMarkdownRenderer, PlainMarkdown>();
        services.AddSingleton<IRichTextSanitizer, RichTextSanitizer>();
        services.AddSingleton<ISignatureVerifier>(Verifier);
        services.AddSingleton<ISignatureInspector>(Inspector);
        services.AddSingleton<IEuropeanValidator>(European);
        services.AddSingleton<IEuropeanSignatureVerifier>(EuropeanSignatures);
        services.AddSingleton(Options.Create(new EuropeanValidationOptions()));
        services.AddSingleton(Options.Create(Import));
        services.AddSingleton(DataProtection);
        services.AddSingleton(Options.Create(Signing));
        services.AddSingleton(Options.Create(RateLimits));
        services.AddSingleton(Options.Create(new ConversionOptions()));
        services.AddSingleton(Options.Create(new LongTermOptions()));
        services.AddSingleton(Options.Create(Preservation));
        services.AddSingleton(Options.Create(LongTermCopies));
        services.AddSingleton(Options.Create(Annulment));
        services.AddSingleton(Options.Create(ExternalSigning));
        services.AddSingleton(Options.Create(ExternalLimits));
        services.AddSingleton(Requests);
        services.AddSingleton<SignInGuardStore>();
        services.AddSingleton(Options.Create(new ContractOptions()));
        services.AddSingleton<IDocumentConverter>(Converter);
        services.AddSingleton<IDocumentNumberGenerator>(RealNumbers ? new DocumentNumberGenerator(db, Clock) : Numbers);

        // The request works in organization A; signers from elsewhere are admitted as in production.
        var organization = new OrganizationContext();
        organization.Enter(new Organization(World.A.Id, World.A.Code, World.A.Name, "odc_tests_org_a"), access);
        services.AddSingleton(organization);
        services.AddSingleton<IAccountPermissions>(provider => new ScriptedPermissions(new ResolvedPermissions(provider.GetRequiredService<IPermissionResolver>()), PermissionsElsewhere));
        services.AddSingleton<ExternalParticipants>();
        services.AddMemoryCache();
        services.AddSingleton<AccessCache>();
        services.AddSingleton<Memberships>();
        services.AddSingleton<IAcrossOrganizations>(static provider => new SingleOrganization(provider));
        services.AddSingleton<OrganizationRegistry>();
        services.AddSingleton<OrganizationSchema>();
        services.AddSingleton<OrganizationScopes>();
        services.AddSingleton<DeliveredMessage>();
        services.AddSingleton(Options.Create(new EmailOptions { SiteUrl = "https://odc.test/" }));

        // The files are written and read for real: a fake would hide a value the report service does not take.
        services.AddSingleton(World.Blobs);
        services.AddReporting();
        services.AddSingleton<SpreadsheetLane>();
        services.AddSingleton<ITableReader, LocalTableReader>();
        Configure?.Invoke(services);
        return new Session(services.BuildServiceProvider());
    }

    /// <summary>
    /// Opens a master context of a request of its own: on the same database, its account changes copied into that
    /// request's organization context, as the world's master copies them into the shared one.
    /// </summary>
    /// <param name="db">The organization context of the request.</param>
    /// <returns>The master context (disposed with the world).</returns>
    private MasterDbContext OpenMaster(OrganizationDbContext db)
    {
        var master = new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(_masterOptions)
            .AddInterceptors(new MemberSync((profiles, _, cancellationToken) => MemberSync.CopyAsync(db, profiles, cancellationToken), null))
            .Options);
        lock (_ownMasters)
        {
            _ownMasters.Add(master);
        }

        return master;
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
        World.Master.Roles.Add(role);
        return role;
    }

    /// <summary>
    /// The services of one user (handlers wrapped in the production pipeline).
    /// </summary>
    /// <param name="provider">The container.</param>
    internal sealed class Session(IServiceProvider provider)
    {
        /// <summary>
        /// Resolves a service.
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
            try
            {
                return (Task<TResponse>)contract.GetMethod(nameof(IRequestHandler<,>.HandleAsync))!.Invoke(handler, [request, TestContext.Current.CancellationToken])!;
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                throw exception.InnerException;
            }
        }
    }

    /// <summary>
    /// A clock the tests move by hand.
    /// </summary>
    /// <param name="now">The starting moment.</param>
    internal sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        /// <summary>Gets or sets the current moment.</summary>
        public DateTimeOffset Now { get; set; } = now;

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>
    /// Keeps files in memory with their real SHA-256 digests and records deletions.
    /// </summary>
    /// <param name="clock">Tells when a file is written (the system's by default).</param>
    internal sealed class HashingFileStorage(TimeProvider? clock = null) : IFileStorage
    {
        /// <summary>
        /// When each file was written; one a test put there by hand counts as written long ago.
        /// </summary>
        private readonly Dictionary<string, DateTimeOffset> _written = [];

        /// <summary>Gets the stored files by key.</summary>
        public Dictionary<string, byte[]> Stored { get; } = [];

        /// <summary>Gets the keys deleted so far.</summary>
        public List<string> Deleted { get; } = [];

        /// <summary>Gets or sets which files the disk refuses to delete, by key.</summary>
        public Func<string, bool>? RefusesToDelete { get; set; }

        /// <inheritdoc />
        public async Task<StoredBlob> SaveAsync(Stream content, string category, long maxSize, CancellationToken cancellationToken)
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            var key = $"{category}/{Guid.NewGuid():N}";
            lock (Stored)
            {
                Stored[key] = buffer.ToArray();
                _written[key] = (clock ?? TimeProvider.System).GetUtcNow();
            }

            return new StoredBlob(key, buffer.Length, Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray())));
        }

        /// <inheritdoc />
        public Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
        {
            lock (Stored)
            {
                // A file that is gone fails as in the storages of production.
                return Stored.TryGetValue(storageKey, out var content)
                    ? Task.FromResult<Stream>(new MemoryStream(content))
                    : Task.FromException<Stream>(new FileNotFoundException("The stored file is gone.", storageKey));
            }
        }

        /// <inheritdoc />
        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            if (RefusesToDelete?.Invoke(storageKey) == true)
            {
                return Task.FromException(new IOException("The file is in use."));
            }

            lock (Stored)
            {
                Stored.Remove(storageKey);
                Deleted.Add(storageKey);
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public IAsyncEnumerable<ListedFile> ListAsync(string category, string? after, CancellationToken cancellationToken)
        {
            lock (Stored)
            {
                ListedFile[] files =
                [
                    .. In(category)
                        .Where(key => string.CompareOrdinal(key, after) > 0)
                        .Order(StringComparer.Ordinal)
                        .Select(key => new ListedFile(key, _written.GetValueOrDefault(key))),
                ];
                return files.ToAsyncEnumerable();
            }
        }

        /// <summary>
        /// Returns the keys stored under a category.
        /// </summary>
        /// <param name="category">The category.</param>
        /// <returns>The keys.</returns>
        public IReadOnlyList<string> In(string category) => [.. Stored.Keys.Where(k => k.StartsWith(category + "/", StringComparison.Ordinal))];
    }

    /// <summary>
    /// Verifies signature files written as <c>SIG:serial1,serial2,…</c>: one signature per serial number, the last one
    /// being the newest. A first signature names one serial; an appended one repeats the previous file's serials and adds
    /// one. The certificate is the newest serial's, the signing time the moment of receipt. Any other content is refused.
    /// </summary>
    internal sealed class ScriptedSignatureVerifier : ISignatureVerifier
    {
        /// <summary>
        /// The organization the certificate of a seal names.
        /// </summary>
        public const string SealName = "Організація печатки";

        /// <summary>Gets or sets who verifies the next signatures.</summary>
        public SignatureCheck Check { get; set; } = SignatureCheck.Server;

        /// <summary>Gets or sets the refusal of the next signatures, or <see langword="null"/>.</summary>
        public Error? Refusal { get; set; }

        /// <summary>Gets the evidence of the last verification.</summary>
        public SignatureEvidence? Last { get; private set; }

        /// <summary>Gets or sets what runs inside the next verifications before they answer (e.g. holds one back).</summary>
        public Action<SignatureEvidence>? During { get; set; }

        /// <summary>Gets or sets the level of the next signatures, or <see langword="null"/> for the one the route asks for.</summary>
        public string? Level { get; set; }

        /// <summary>Gets or sets what runs inside the next verification only, before it answers (e.g. another request).</summary>
        public Func<Task>? Meanwhile { get; set; }

        /// <summary>
        /// Gets or sets a real verifier that answers the next verifications instead of the script (a signature of a test
        /// certification authority: the confirmation of a taxpayer number), or <see langword="null"/>.
        /// </summary>
        public ISignatureVerifier? Inner { get; set; }

        /// <summary>
        /// Builds the content of a signature file.
        /// </summary>
        /// <param name="serials">The signers' certificate serial numbers.</param>
        /// <returns>The bytes.</returns>
        public static byte[] File(params string[] serials) => Encoding.UTF8.GetBytes("SIG:" + string.Join(',', serials));

        /// <summary>
        /// Returns the certificate the verifier reads for a serial number.
        /// </summary>
        /// <param name="serial">The serial number.</param>
        /// <returns>The certificate.</returns>
        public static SignerCertificate Certificate(string serial) => new($"Підписант {serial}", "ТОВ «Тест»", "1234567899", "КНЕДП «Тест»", serial, null, null);

        /// <inheritdoc />
        public async Task<Result<VerifiedSignature>> VerifyAsync(SignatureEvidence evidence, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(evidence);
            Last = evidence;
            During?.Invoke(evidence);
            if (Meanwhile is { } meanwhile)
            {
                Meanwhile = null;
                await meanwhile();
            }

            if (Refusal is { } refusal)
            {
                return refusal;
            }

            if (Inner is { } inner)
            {
                return await inner.VerifyAsync(evidence, cancellationToken);
            }

            if (Serials(evidence.Signed) is not { Length: > 0 } serials)
            {
                return Error.Validation("Не вдалося прочитати файл підпису. Підпишіть ще раз.", "signature_unreadable");
            }

            if (evidence.Previous is { } previous)
            {
                if (Serials(previous) is not { } before || serials.Length != before.Length + 1 || !serials.Take(before.Length).SequenceEqual(before))
                {
                    return Error.Validation("Файл підпису не містить попередніх підписів документа.", "signature_chain");
                }
            }
            else if (serials.Length != 1)
            {
                return Error.Validation("Файл має містити рівно один підпис.", "signature_signers");
            }

            var seal = evidence.SealOf is { } code ? new SealOwner(code, SealName) : null;
            return new VerifiedSignature(Certificate(serials[^1]), evidence.Now, Check, Level ?? evidence.Level ?? "BES", seal);
        }

        /// <summary>
        /// Parses the serial numbers.
        /// </summary>
        /// <param name="signature">The bytes.</param>
        /// <returns>The serial numbers, or <see langword="null"/>.</returns>
        private static string[]? Serials(ReadOnlyMemory<byte> signature)
        {
            var text = Encoding.UTF8.GetString(signature.Span);
            return text.StartsWith("SIG:", StringComparison.Ordinal) ? text[4..].Split(',', StringSplitOptions.RemoveEmptyEntries) : null;
        }
    }

    /// <summary>
    /// Records the audit entries.
    /// </summary>
    internal sealed class RecordedAudit : IAuditLogger
    {
        /// <summary>
        /// The entries no save has written yet.
        /// </summary>
        private readonly UnsavedEntries<(string Action, string? EntityType, string? EntityId, string? Details)> _unsaved;

        /// <summary>
        /// Initializes a new instance of the <see cref="RecordedAudit"/> class.
        /// </summary>
        public RecordedAudit() => _unsaved = new(Entries);

        /// <summary>Gets the entries added to the unit of work.</summary>
        public List<(string Action, string? EntityType, string? EntityId, string? Details)> Entries { get; } = [];

        /// <summary>
        /// Returns the actions recorded so far.
        /// </summary>
        /// <returns>The actions.</returns>
        public IReadOnlyList<string> Actions() => [.. Entries.Select(static e => e.Action)];

        /// <inheritdoc />
        public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either)
            => _unsaved.Add((action, entityType, entityId, details), trail);

        /// <inheritdoc />
        public void AddFor(string action, Guid userId, string? userName, string? details = null)
            => _unsaved.Add((action, null, userId.ToString(), details), AuditTrail.Platform);

        /// <inheritdoc />
        public void Discard() => _unsaved.Discard();

        /// <summary>
        /// Watches the saves of a request's databases: an entry they wrote is not taken back by a later
        /// <see cref="Discard"/>.
        /// </summary>
        /// <param name="contexts">The databases.</param>
        public void Watch(params DbContext[] contexts) => _unsaved.Watch(contexts);

        /// <inheritdoc />
        public Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken)
        {
            lock (Entries)
            {
                Entries.Add((action, null, userId?.ToString(), details));
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Issues registration numbers <c>2026/000001</c>, <c>2026/000002</c> and so on.
    /// </summary>
    internal sealed class CountingNumbers : IDocumentNumberGenerator
    {
        /// <summary>
        /// The last issued number.
        /// </summary>
        private int _last;

        /// <summary>Gets or sets a value indicating whether the next call fails with a domain error (a broken number).</summary>
        public bool IssueInvalid { get; set; }

        /// <inheritdoc />
        public Task<string> GetNextAsync(DocumentType type, string unitCode, CancellationToken cancellationToken)
            => Task.FromResult(IssueInvalid ? new string('9', 40) : $"2026/{Interlocked.Increment(ref _last):D6}");
    }

    /// <summary>
    /// Accepts any file whose first byte is not zero as a 100×80 image and records the crops it was given.
    /// </summary>
    internal sealed class ScriptedImageProcessor : IImageProcessor
    {
        /// <summary>Gets the crops passed to the processor.</summary>
        public List<ImageCrop?> Crops { get; } = [];

        /// <inheritdoc />
        public async Task<ProcessedImage?> ProcessAsync(Stream source, long length, MediaPurpose purpose, ImageCrop? crop, CancellationToken cancellationToken)
        {
            Crops.Add(crop);
            var first = new byte[1];
            await source.ReadExactlyAsync(first, cancellationToken);
            return first[0] == 0 ? null : new ProcessedImage([1, 2, 3, 4], [5, 6], 100, 80);
        }
    }

    /// <summary>
    /// One request, whichever thread asks (the framework's accessor remembers it per asynchronous flow).
    /// </summary>
    private sealed class FixedRequest : IHttpContextAccessor
    {
        /// <inheritdoc />
        public HttpContext? HttpContext { get; set; } = new DefaultHttpContext();
    }

    /// <summary>
    /// A fixed current user.
    /// </summary>
    /// <param name="id">The user identifier, or <see langword="null"/> for an anonymous caller.</param>
    /// <param name="permissions">The effective permissions.</param>
    private sealed class StaticUser(Guid? id, IReadOnlySet<string> permissions) : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => id is not null;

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
    /// A Markdown renderer that returns the source.
    /// </summary>
    private sealed class PlainMarkdown : IMarkdownRenderer
    {
        /// <inheritdoc />
        public string ToHtml(string markdown) => markdown;
    }
}
