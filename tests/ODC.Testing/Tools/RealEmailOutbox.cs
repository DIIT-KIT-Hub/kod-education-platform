using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.Testing.Tools;

/// <summary>
/// The real e-mail outbox on the master database of <see cref="TwoOrganizations"/> (in place of the recording fake),
/// with a record of every save of that database: which properties of accounts it changed and how many e-mails it
/// wrote with them — so a test shows that a notice is written by the very save of the change it tells about (review
/// R4-Q03).
/// </summary>
internal sealed class RealEmailOutbox : IDisposable
{
    /// <summary>
    /// The master database.
    /// </summary>
    private readonly MasterDbContext _master;

    /// <summary>
    /// Initializes a new instance of the <see cref="RealEmailOutbox"/> class and starts recording the saves.
    /// </summary>
    /// <param name="master">The master database of the world.</param>
    public RealEmailOutbox(MasterDbContext master)
    {
        _master = master;
        _master.SavingChanges += OnSaving;
    }

    /// <summary>
    /// Gets the encryption of the stored messages.
    /// </summary>
    public EmailQueue Queue { get; } = new(new EphemeralDataProtectionProvider());

    /// <summary>
    /// Gets the saves of the master database in order: the properties of accounts each changed and the e-mails it wrote.
    /// </summary>
    public List<(IReadOnlyList<string> Changed, int Notices)> Saves { get; } = [];

    /// <summary>
    /// Registers the real outbox in a container of <c>TwoOrganizations.As</c>.
    /// </summary>
    /// <param name="services">The services.</param>
    public void Register(IServiceCollection services)
    {
        services.AddSingleton(Queue);
        services.AddSingleton(Options.Create(new EmailOptions { SiteUrl = "https://odc.test/", PickupDirectory = "not-used-by-these-tests" }));
        services.AddScoped<EmailWakeInterceptor>();
        services.AddScoped<IEmailOutbox, EmailOutbox>();
    }

    /// <summary>
    /// Reads the e-mails the master database holds, oldest first.
    /// </summary>
    /// <returns>The messages.</returns>
    public List<EmailMessage> Stored()
        => [.. _master.OutboxEmails.AsNoTracking().OrderBy(static e => e.CreatedAt).AsEnumerable().Select(row => Queue.Open(row.Payload))];

    /// <summary>
    /// Counts the e-mails waiting in the master database's unit of work (added, not saved yet).
    /// </summary>
    /// <returns>The number of e-mails.</returns>
    public int Pending() => _master.ChangeTracker.Entries<OutboxEmail>().Count(static e => e.State == EntityState.Added);

    /// <inheritdoc />
    public void Dispose()
    {
        _master.SavingChanges -= OnSaving;
        Queue.Dispose();
    }

    /// <summary>
    /// Records what a save of the master database is about to write.
    /// </summary>
    /// <param name="sender">The context.</param>
    /// <param name="e">The event.</param>
    private void OnSaving(object? sender, SavingChangesEventArgs e)
    {
        var tracker = _master.ChangeTracker;
        var changed = tracker.Entries<User>()
            .Where(static u => u.State == EntityState.Modified)
            .SelectMany(static u => u.Properties.Where(static p => p.IsModified).Select(static p => p.Metadata.Name))
            .ToList();
        Saves.Add((changed, Pending()));
    }
}
