using System.Data.Common;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Contracts.Services;
using ODC.Modules.Integrations.Webhooks.Commands.CreateWebhook;
using ODC.Modules.Integrations.Webhooks.Commands.DeleteWebhook;
using ODC.Modules.Integrations.Webhooks.Commands.RetryWebhookDelivery;
using ODC.Modules.Integrations.Webhooks.Commands.RotateWebhookSecret;
using ODC.Modules.Integrations.Webhooks.Commands.TestWebhook;
using ODC.Modules.Integrations.Webhooks.Commands.UpdateWebhook;
using ODC.Modules.Integrations.Webhooks.Domain;
using ODC.Modules.Integrations.Webhooks.EventHandlers;
using ODC.Modules.Integrations.Webhooks.Queries.ListWebhookDeliveries;
using ODC.Modules.Integrations.Webhooks.Queries.ListWebhooks;
using ODC.Modules.Integrations.Webhooks.Services;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.UnitTests.Webhooks;

/// <summary>
/// The webhooks of an organization on PostgreSQL: their slices, the queue the events fill and the sender that empties it.
/// </summary>
public sealed class WebhookTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The address of the other system.
    /// </summary>
    private const string Address = "https://hooks.example.com/odc?token=t0p";

    /// <summary>
    /// How long a test waits for what happens at once.
    /// </summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 24, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The audit trail.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The other system.
    /// </summary>
    private readonly Receiver _receiver = new();

    /// <summary>
    /// The keys of Data Protection.
    /// </summary>
    private readonly EphemeralDataProtectionProvider _protection = new();

    /// <summary>
    /// The databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The organizations and people.
    /// </summary>
    private readonly TwoOrganizations _cabinet;

    /// <summary>
    /// The services of whoever keeps the webhooks.
    /// </summary>
    private readonly TwoOrganizations.Services _keeper;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebhookTests"/> class.
    /// </summary>
    /// <param name="database">The databases.</param>
    public WebhookTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        _cabinet = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
        _keeper = _cabinet.As(_cabinet.HrA, [Permissions.Integrations.Manage], Configure);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        _receiver.Dispose();
        _cabinet.Dispose();
    }

    [Fact]
    public async Task The_secret_is_shown_once_and_kept_protected_and_the_trail_names_the_host_alone()
    {
        var created = await CreateAsync("Облік");

        var kept = await _cabinet.Db.Set<WebhookSubscription>().AsNoTracking().SingleAsync(Token);
        Assert.StartsWith(WebhookSecrets.Beginning, created.Secret, StringComparison.Ordinal);
        Assert.DoesNotContain(created.Secret, kept.Secret, StringComparison.Ordinal);
        Assert.Equal(created.Secret, new WebhookSecrets(_protection).Read(kept.Id, kept.Secret));
        Assert.Null(new WebhookSecrets(_protection).Read(Guid.NewGuid(), kept.Secret));
        Assert.Contains("hooks.example.com", _audit.Entries[0].Details, StringComparison.Ordinal);
        Assert.DoesNotContain("t0p", _audit.Entries[0].Details, StringComparison.Ordinal);

        var rotated = (await _keeper.SendAsync(new RotateWebhookSecretCommand(created.Id))).Ok();
        Assert.NotEqual(created.Secret, rotated.Secret);
        Assert.Equal([AuditActions.WebhookCreated, AuditActions.WebhookSecretRotated], _audit.Actions());
    }

    [Fact]
    public async Task A_name_is_taken_once_and_an_organization_has_ten_webhooks()
    {
        await CreateAsync("Облік");
        Assert.Equal(WebhookService.NameTakenCode, (await _keeper.SendAsync(Creation("облік"))).Error?.Code);
        _cabinet.Db.DiscardChanges();
        for (var i = 1; i < 10; i++)
        {
            await CreateAsync($"Облік {i}");
        }

        Assert.Equal(CreateWebhookHandler.LimitCode, (await _keeper.SendAsync(Creation("Зайвий"))).Error?.Code);
        Assert.Equal(10, (await _keeper.SendAsync(new ListWebhooksQuery())).Count);
    }

    [Fact]
    public async Task Only_a_holder_of_the_permission_reads_and_changes_them()
    {
        var created = await CreateAsync("Облік");
        var employee = _cabinet.As(_cabinet.EmployeeA, [Permissions.Documents.View, Permissions.Integrations.Use], Configure);

        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(Creation("Інший"))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new DeleteWebhookCommand(created.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await _keeper.SendAsync(new DeleteWebhookCommand(Guid.NewGuid()))).Failure());
        Assert.Equal(ErrorType.Validation, (await _keeper.SendAsync(new UpdateWebhookCommand(created.Id, "Облік", "https://10.0.0.1/", [WebhookEvents.Signed], true))).Failure());
    }

    [Fact]
    public async Task An_event_is_queued_once_for_every_webhook_that_asked_for_it()
    {
        var created = await CreateAsync("Облік");
        await CreateAsync("Відмови", WebhookEvents.Refused);
        await CreateAsync("Вимкнений", isActive: false);
        var document = new DocumentSigningFactsDto(Guid.NewGuid(), "17-2026", "Таємна назва", "Таємний опис", DocumentSigningStage.InSigning, _cabinet.HrA.Id, [_cabinet.EmployeeA.Id], [], [], [], _time.GetUtcNow().AddHours(-1), null, null, true);
        var message = Guid.CreateVersion7();

        await ReactAsync(message, document);
        await ReactAsync(message, document);

        var delivery = await _cabinet.Db.Set<WebhookDelivery>().AsNoTracking().SingleAsync(Token);
        Assert.Equal((created.Id, WebhookEvents.Signed, message), (delivery.SubscriptionId, delivery.EventType, delivery.EventId));
        Assert.DoesNotContain("Таємн", JsonElement.Parse(delivery.Payload).GetProperty("data").ToString(), StringComparison.Ordinal);
        var body = JsonElement.Parse(delivery.Payload);
        Assert.Equal(delivery.Id, body.GetProperty("id").GetGuid());
        Assert.Equal(_cabinet.A.Code, body.GetProperty("organization").GetProperty("code").GetString());
        Assert.Equal((document.Id, "17-2026", "InSigning"), (body.GetProperty("data").GetProperty("documentId").GetGuid(), body.GetProperty("data").GetProperty("number").GetString(), body.GetProperty("data").GetProperty("status").GetString()));
    }

    [Fact]
    public async Task A_registration_is_told_only_to_the_webhooks_that_asked_for_it()
    {
        await CreateAsync("Підписи");
        var created = await CreateAsync("Реєстрація", WebhookEvents.Registered);
        var document = new DocumentSigningFactsDto(Guid.NewGuid(), "ВИХ-2026/000001", "Таємна назва", null, DocumentSigningStage.Signed, _cabinet.HrA.Id, [], [], [], [], _time.GetUtcNow().AddHours(-1), null, null, true);
        var reaction = new DocumentWebhooks(_cabinet.Db, new Facts(document), new DeliveredMessage { Id = Guid.CreateVersion7() }, _keeper.Get<OrganizationContext>(), new WebhookSchedule(), _time);

        await reaction.HandleAsync(new DocumentRegistered(document.Id, RegistrarId: null), Token);

        var delivery = await _cabinet.Db.Set<WebhookDelivery>().AsNoTracking().SingleAsync(Token);
        Assert.Equal((created.Id, WebhookEvents.Registered), (delivery.SubscriptionId, delivery.EventType));
        Assert.Equal("ВИХ-2026/000001", JsonElement.Parse(delivery.Payload).GetProperty("data").GetProperty("number").GetString());
    }

    [Fact]
    public async Task A_person_without_an_account_is_no_actor_of_the_event()
    {
        // Review R10-E10: the place of an invited person on the route was told as the identifier of an account.
        await CreateAsync("Облік");
        var document = new DocumentSigningFactsDto(Guid.NewGuid(), "19-2026", "Таємна назва", null, DocumentSigningStage.InSigning, _cabinet.HrA.Id, [], [], [], [], _time.GetUtcNow().AddHours(-1), null, null, true);
        var reaction = new DocumentWebhooks(_cabinet.Db, new Facts(document), new DeliveredMessage { Id = Guid.CreateVersion7() }, _keeper.Get<OrganizationContext>(), new WebhookSchedule(), _time);

        await reaction.HandleAsync(new DocumentSigningProgressed(document.Id, Guid.NewGuid(), DocumentProgressStep.Signed, External: true), Token);

        var delivery = await _cabinet.Db.Set<WebhookDelivery>().AsNoTracking().SingleAsync(Token);
        Assert.Equal(JsonValueKind.Null, JsonElement.Parse(delivery.Payload).GetProperty("data").GetProperty("actorId").ValueKind);
    }

    [Fact]
    public async Task An_organization_whose_visit_goes_on_keeps_no_other_waiting()
    {
        // Review R10-E04: a round waited for its slowest organization, and every other one with it.
        var created = await CreateAsync("Облік");
        Assert.True((await _keeper.SendAsync(new TestWebhookCommand(created.Id))).IsSuccess);
        var held = new HeldConnection();
        var slow = new DbContextOptionsBuilder<OrganizationDbContext>(_database.OrganizationOptions).AddInterceptors(held).Options;
        var services = new ServiceCollection()
            .AddScoped<OrganizationContext>()
            .AddScoped(provider => new OrganizationDbContext(provider.GetRequiredService<OrganizationContext>().Require().Id == _cabinet.A.Id ? slow : _database.OrganizationOptions));
        _audit.Register(services);
        await using var provider = services.BuildServiceProvider();
        var schema = _keeper.Get<OrganizationSchema>();
        var schedule = _keeper.Get<WebhookSchedule>();
        var scopes = new OrganizationScopes(provider.GetRequiredService<IServiceScopeFactory>(), schema, NullLogger<OrganizationScopes>.Instance);
        using var service = new WebhookDeliveryService(_keeper.Get<OrganizationRegistry>(), schema, scopes, _keeper.Get<WebhookSender>(), schedule, _time, NullLogger<WebhookDeliveryService>.Instance);

        // The tests keep both organizations in one database: B's visit sends what A's never came to.
        await service.RunOnceAsync(Token).WaitAsync(Patience, Token);
        await _receiver.Asked.WaitAsync(Patience, Token);

        // While A's visit goes on, no round begins another, and what is expected of A stays expected.
        schedule.Expect(_cabinet.A.Id, _time.GetUtcNow());
        await service.RunOnceAsync(Token).WaitAsync(Patience, Token);
        Assert.Equal(1, held.Attempts);

        held.Release();
        Assert.Equal(1, await service.FinishVisitsAsync().WaitAsync(Patience, Token));
        Assert.True(schedule.TakeDue(_cabinet.A.Id, _time.GetUtcNow()));
        Assert.Equal(WebhookDeliveryStatus.Delivered, (await _cabinet.Db.Set<WebhookDelivery>().AsNoTracking().SingleAsync(Token)).Status);
    }

    [Fact]
    public async Task An_annulment_is_told_without_its_reason()
    {
        await CreateAsync("Підписи");
        var created = await CreateAsync("Анулювання", WebhookEvents.Annulled);
        var document = new DocumentSigningFactsDto(Guid.NewGuid(), "18-2026", "Таємна назва", null, DocumentSigningStage.Annulled, _cabinet.HrA.Id, [], [], [], [], _time.GetUtcNow().AddHours(-1), null, null, true);
        var reaction = new DocumentWebhooks(_cabinet.Db, new Facts(document), new DeliveredMessage { Id = Guid.CreateVersion7() }, _keeper.Get<OrganizationContext>(), new WebhookSchedule(), _time);

        await reaction.HandleAsync(new DocumentAnnulled(document.Id, Guid.NewGuid(), ActorId: null), Token);

        var delivery = await _cabinet.Db.Set<WebhookDelivery>().AsNoTracking().SingleAsync(Token);
        Assert.Equal((created.Id, WebhookEvents.Annulled), (delivery.SubscriptionId, delivery.EventType));
        Assert.Equal("Annulled", JsonElement.Parse(delivery.Payload).GetProperty("data").GetProperty("status").GetString());
        Assert.DoesNotContain("Таємн", delivery.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_delivery_is_signed_and_logged()
    {
        var created = await CreateAsync("Облік");
        Assert.True((await _keeper.SendAsync(new TestWebhookCommand(created.Id))).IsSuccess);

        Assert.Equal(1, await VisitAsync());

        var request = Assert.Single(_receiver.Requests);
        var time = _time.GetUtcNow().ToUnixTimeSeconds();
        Assert.Equal(Address, request.Address);
        Assert.Equal(WebhookSignature.Sign(created.Secret, time, request.Body), request.Headers["ODC-Signature"]);
        Assert.Equal((WebhookEvents.Ping, "ODC-Webhooks"), (request.Headers["ODC-Event"], request.Headers["User-Agent"]));
        var logged = Assert.Single((await _keeper.SendAsync(new ListWebhookDeliveriesQuery(created.Id, new PageRequest()))).Ok().Items);
        Assert.Equal((WebhookDeliveryStatus.Delivered, 1, (int?)200, request.Headers["ODC-Delivery"]), (logged.Status, logged.Attempts, logged.LastStatusCode, logged.Id.ToString()));

        // Nothing is due any more; a person sends it again by hand.
        Assert.Equal(0, await VisitAsync());
        Assert.True((await _keeper.SendAsync(new RetryWebhookDeliveryCommand(created.Id, logged.Id))).IsSuccess);
        Assert.Equal(1, await VisitAsync());
    }

    [Fact]
    public async Task A_failure_is_tried_again_after_its_pause_and_a_gone_address_switches_the_webhook_off()
    {
        var created = await CreateAsync("Облік");
        await _keeper.SendAsync(new TestWebhookCommand(created.Id));
        _receiver.Answer = HttpStatusCode.Redirect;
        Assert.Equal(1, await VisitAsync());
        Assert.Equal(0, await VisitAsync());

        _time.Advance(WebhookDelivery.FirstPause);
        _receiver.Answer = HttpStatusCode.Gone;
        Assert.Equal(1, await VisitAsync());

        var webhook = Assert.Single(await _keeper.SendAsync(new ListWebhooksQuery()));
        Assert.Equal((false, (WebhookDisabling?)WebhookDisabling.Gone), (webhook.IsActive, webhook.DisabledReason));
        Assert.Contains(AuditActions.WebhookDisabled, _audit.Actions());

        // One that is off sends nothing, not even a test.
        _time.Advance(TimeSpan.FromHours(1));
        Assert.Equal(0, await VisitAsync());
        _cabinet.Db.DiscardChanges();
        Assert.Equal(WebhookService.InactiveCode, (await _keeper.SendAsync(new TestWebhookCommand(created.Id))).Error?.Code);
    }

    [Fact]
    public async Task A_claimed_delivery_is_nobody_elses_until_its_lease_ends()
    {
        var created = await CreateAsync("Облік");
        await _keeper.SendAsync(new TestWebhookCommand(created.Id));
        var sender = _keeper.Get<WebhookSender>();

        Assert.Single(await sender.ClaimAsync(_cabinet.Db, Token));
        Assert.Empty(await sender.ClaimAsync(_cabinet.Db, Token));

        _time.Advance(WebhookSender.Lease);
        Assert.Single(await sender.ClaimAsync(_cabinet.Db, Token));
    }

    [Fact]
    public async Task Delivered_events_go_after_two_weeks_and_undelivered_ones_after_a_month()
    {
        var created = await CreateAsync("Облік");
        var delivered = new WebhookDelivery(Guid.NewGuid(), created.Id, Guid.NewGuid(), WebhookEvents.Signed, "{}", _time.GetUtcNow());
        delivered.Succeeded(200, _time.GetUtcNow());
        var dead = new WebhookDelivery(Guid.NewGuid(), created.Id, Guid.NewGuid(), WebhookEvents.Signed, "{}", _time.GetUtcNow());
        for (var i = 0; i < WebhookDelivery.MaxAttempts; i++)
        {
            dead.Failed(WebhookFailure.Timeout, null, _time.GetUtcNow());
        }

        _cabinet.Db.AddRange(delivered, dead);
        await _cabinet.Db.SaveChangesAsync(Token);
        _cabinet.Db.DiscardChanges();
        var sender = _keeper.Get<WebhookSender>();

        _time.Advance(TimeSpan.FromDays(15));
        Assert.Equal(1, await sender.PruneAsync(_cabinet.Db, Token));
        _time.Advance(TimeSpan.FromDays(16));
        Assert.Equal(1, await sender.PruneAsync(_cabinet.Db, Token));
    }

    [Fact]
    public async Task The_log_is_sorted_by_every_column_and_newest_first_without_one()
    {
        var created = await CreateAsync("Облік");
        var now = _time.GetUtcNow();
        var waiting = new WebhookDelivery(Guid.NewGuid(), created.Id, Guid.NewGuid(), WebhookEvents.Signed, "{}", now);
        var delivered = new WebhookDelivery(Guid.NewGuid(), created.Id, Guid.NewGuid(), WebhookEvents.Approved, "{}", now.AddMinutes(1));
        delivered.Succeeded(204, now.AddMinutes(10));
        var dead = new WebhookDelivery(Guid.NewGuid(), created.Id, Guid.NewGuid(), WebhookEvents.Refused, "{}", now.AddMinutes(2));
        for (var i = 0; i < WebhookDelivery.MaxAttempts; i++)
        {
            dead.Failed(WebhookFailure.Status, 500, now.AddMinutes(5));
        }

        _cabinet.Db.AddRange(waiting, delivered, dead);
        await _cabinet.Db.SaveChangesAsync(Token);
        _cabinet.Db.DiscardChanges();

        Assert.Equal([dead.Id, delivered.Id, waiting.Id], await LogAsync(created.Id, null));
        Assert.Equal([dead.Id, delivered.Id, waiting.Id], await LogAsync(created.Id, "unknown"));
        Assert.Equal([delivered.Id, dead.Id, waiting.Id], await LogAsync(created.Id, "event"));
        Assert.Equal([waiting.Id, delivered.Id, dead.Id], await LogAsync(created.Id, "status"));
        Assert.Equal([dead.Id, delivered.Id, waiting.Id], await LogAsync(created.Id, "status", descending: true));
        Assert.Equal([waiting.Id, delivered.Id, dead.Id], await LogAsync(created.Id, "attempts"));
        Assert.Equal([waiting.Id, dead.Id, delivered.Id], await LogAsync(created.Id, "time"));

        // A delivery nothing answered has no code and comes last either way.
        Assert.Equal([delivered.Id, dead.Id, waiting.Id], await LogAsync(created.Id, "code"));
        Assert.Equal([dead.Id, delivered.Id, waiting.Id], await LogAsync(created.Id, "code", descending: true));
    }

    [Fact]
    public async Task Webhooks_set_up_at_the_same_moment_never_pass_the_limit_together()
    {
        for (var i = 1; i < 10; i++)
        {
            await CreateAsync($"Облік {i}");
        }

        var contexts = new List<DbContext>();
        try
        {
            var sessions = Requests(_cabinet.HrA, [Permissions.Integrations.Manage], contexts);
            var results = await Task.WhenAll(sessions.Select((session, i) => session.SendAsync(Creation($"Новий {i}"))));

            Assert.All(results.Where(static r => !r.IsSuccess), static r => Assert.Equal(CreateWebhookHandler.LimitCode, r.Error?.Code));
            Assert.Single(results, static r => r.IsSuccess);
        }
        finally
        {
            foreach (var context in contexts)
            {
                await context.DisposeAsync();
            }
        }

        Assert.Equal(10, await _cabinet.Db.Set<WebhookSubscription>().CountAsync(Token));
    }

    [Fact]
    public async Task An_answer_that_came_as_the_server_stopped_is_written_down()
    {
        var created = await CreateAsync("Облік");
        Assert.True((await _keeper.SendAsync(new TestWebhookCommand(created.Id))).IsSuccess);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var receiver = new StoppingReceiver(stop);
        var keeper = _cabinet.As(_cabinet.HrA, [Permissions.Integrations.Manage], services =>
        {
            Configure(services);
            services.AddSingleton<IHttpClientFactory>(receiver);
        });
        _cabinet.Db.DiscardChanges();

        _ = await Record.ExceptionAsync(() => keeper.Get<WebhookSender>().VisitAsync(keeper.Get<IServiceProvider>(), keeper.Get<OrganizationContext>().Require(), stop.Token));

        _cabinet.Db.DiscardChanges();
        Assert.Equal(WebhookDeliveryStatus.Delivered, (await _cabinet.Db.Set<WebhookDelivery>().AsNoTracking().SingleAsync(Token)).Status);
    }

    /// <summary>
    /// The command that sets up a webhook.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="type">The event.</param>
    /// <param name="isActive">Whether it is on.</param>
    /// <returns>The command.</returns>
    private static CreateWebhookCommand Creation(string name, string type = WebhookEvents.Signed, bool isActive = true) => new(name, Address, [type], isActive);

    /// <summary>
    /// Sets up a webhook.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="type">The event.</param>
    /// <param name="isActive">Whether it is on.</param>
    /// <returns>The webhook with its secret.</returns>
    private async Task<(Guid Id, string Secret)> CreateAsync(string name, string type = WebhookEvents.Signed, bool isActive = true)
    {
        var created = (await _keeper.SendAsync(Creation(name, type, isActive))).Ok();
        return (created.Id, created.Secret);
    }

    /// <summary>
    /// Eight sessions of one person, each a request of its own with contexts and an e-mail queue of its own.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="permissions">Their permissions.</param>
    /// <param name="contexts">Takes the contexts, for the caller to close.</param>
    /// <returns>The sessions.</returns>
    private List<TwoOrganizations.Services> Requests(User user, string[] permissions, List<DbContext> contexts)
        => [.. Enumerable.Range(0, 8).Select(_ => _cabinet.As(user, permissions, services => Separate(services, contexts)))];

    /// <summary>
    /// Gives a session contexts and an e-mail queue of its own, as a request of its own has them.
    /// </summary>
    /// <param name="services">The services of the session.</param>
    /// <param name="contexts">Takes the contexts, for the caller to close.</param>
    private void Separate(IServiceCollection services, List<DbContext> contexts)
    {
        Configure(services);
        var master = new MasterDbContext(_database.MasterOptions);
        var db = new OrganizationDbContext(_database.OrganizationOptions);
        contexts.AddRange([master, db]);
        services.RemoveAll<IDomainEventSource>();
        services.AddSingleton(master);
        services.AddSingleton(db);
        services.AddSingleton<IDomainEventSource>(master);
        services.AddSingleton<IDomainEventSource>(db);
        services.AddSingleton<IEmailOutbox>(new TwoOrganizations.RecordedEmails());
    }

    /// <summary>
    /// Reads the log of a webhook in an order.
    /// </summary>
    /// <param name="id">The webhook.</param>
    /// <param name="sortBy">The column, or <see langword="null"/>.</param>
    /// <param name="descending">Whether the order is descending.</param>
    /// <returns>The identifiers of the deliveries.</returns>
    private async Task<IReadOnlyList<Guid>> LogAsync(Guid id, string? sortBy, bool descending = false)
        => [.. (await _keeper.SendAsync(new ListWebhookDeliveriesQuery(id, new PageRequest { SortBy = sortBy, Descending = descending }))).Ok().Items.Select(static d => d.Id)];

    /// <summary>
    /// Delivers a message of the outbox to the reaction, in a context of its own.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="document">Where the document stands.</param>
    /// <returns>A task.</returns>
    private async Task ReactAsync(Guid message, DocumentSigningFactsDto document)
    {
        var reaction = new DocumentWebhooks(_cabinet.Db, new Facts(document), new DeliveredMessage { Id = message }, _keeper.Get<OrganizationContext>(), new WebhookSchedule(), _time);
        await reaction.HandleAsync(new DocumentSigningProgressed(document.Id, _cabinet.EmployeeA.Id), Token);
        _cabinet.Db.DiscardChanges();
    }

    /// <summary>
    /// Visits the organization's queue once.
    /// </summary>
    /// <returns>The number of attempts.</returns>
    private async Task<int> VisitAsync()
    {
        _cabinet.Db.DiscardChanges();
        return await _keeper.Get<WebhookSender>().VisitAsync(_keeper.Get<IServiceProvider>(), _keeper.Get<OrganizationContext>().Require(), Token);
    }

    /// <summary>
    /// The clock, the audit trail, the keys, empty settings and the scripted other system.
    /// </summary>
    /// <param name="services">The services.</param>
    private void Configure(IServiceCollection services)
    {
        services.AddMetrics();
        services.TryAddSingleton<OdcMetrics>();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton<IDataProtectionProvider>(_protection);
        services.AddSingleton<IHttpClientFactory>(_receiver);
        _audit.Register(services);
    }

    /// <summary>
    /// The facts of one document.
    /// </summary>
    /// <param name="document">The document.</param>
    private sealed class Facts(DocumentSigningFactsDto document) : IDocumentFacts
    {
        /// <inheritdoc />
        public Task<DocumentSigningFactsDto?> GetSigningAsync(Guid documentId, CancellationToken cancellationToken)
            => Task.FromResult(documentId == document.Id ? document : null);

        /// <inheritdoc />
        public Task<DocumentCommentFactsDto?> GetCommentAsync(Guid documentId, Guid commentId, CancellationToken cancellationToken)
            => Task.FromResult<DocumentCommentFactsDto?>(null);

        /// <inheritdoc />
        public Task<DocumentDeadlineFactsDto?> GetDeadlineAsync(Guid documentId, CancellationToken cancellationToken)
            => Task.FromResult<DocumentDeadlineFactsDto?>(null);

        /// <inheritdoc />
        public Task<string?> GetDeadlineReasonAsync(Guid documentId, Guid changeId, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);
    }

    /// <summary>
    /// The other system: records what it got and gives the scripted answer.
    /// </summary>
    private sealed class Receiver : HttpMessageHandler, IHttpClientFactory
    {
        /// <summary>
        /// Ends with the first request.
        /// </summary>
        private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Gets what came.
        /// </summary>
        public List<(string Address, Dictionary<string, string> Headers, string Body)> Requests { get; } = [];

        /// <summary>
        /// Gets a task that ends with the first request.
        /// </summary>
        public Task Asked => _asked.Task;

        /// <summary>
        /// Gets or sets the answer.
        /// </summary>
        public HttpStatusCode Answer { get; set; } = HttpStatusCode.OK;

        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.ToDictionary(static h => h.Key, static h => string.Join(' ', h.Value), StringComparer.OrdinalIgnoreCase);
            Requests.Add((request.RequestUri!.AbsoluteUri, headers, await request.Content!.ReadAsStringAsync(cancellationToken)));
            _asked.TrySetResult();
            return new HttpResponseMessage(Answer) { Content = new StringContent("ok") };
        }
    }

    /// <summary>
    /// A database that does not answer until it is released.
    /// </summary>
    private sealed class HeldConnection : DbConnectionInterceptor
    {
        /// <summary>
        /// Ends when the database answers.
        /// </summary>
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// The connections asked for before the release.
        /// </summary>
        private int _attempts;

        /// <summary>
        /// Gets the number of connections asked for before the release.
        /// </summary>
        public int Attempts => Volatile.Read(ref _attempts);

        /// <summary>
        /// Lets the database answer.
        /// </summary>
        public void Release() => _released.TrySetResult();

        /// <inheritdoc />
        public override async ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (!_released.Task.IsCompleted)
            {
                Interlocked.Increment(ref _attempts);
                await _released.Task.WaitAsync(cancellationToken);
            }

            return result;
        }
    }

    /// <summary>
    /// A receiver that answers in the very moment the server is told to stop.
    /// </summary>
    /// <param name="stop">Tells the server to stop.</param>
    private sealed class StoppingReceiver(CancellationTokenSource stop) : HttpMessageHandler, IHttpClientFactory
    {
        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        /// <inheritdoc />
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await stop.CancelAsync();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
        }
    }
}
