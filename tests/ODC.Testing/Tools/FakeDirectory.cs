using System.Collections.Concurrent;
using System.Text;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Ldap.Services;

namespace ODC.Testing.Tools;

/// <summary>
/// A directory in the test's process behind the client of the cabinet: it knows its people, answers like Active Directory
/// does, and remembers every search and every password it was sent, so a test can tell which one never left the cabinet.
/// </summary>
internal sealed class FakeDirectory : ILdapClient
{
    /// <summary>The host.</summary>
    public const string Host = "dc1.company.example";

    /// <summary>The address.</summary>
    public const string Address = "ldaps://" + Host;

    /// <summary>The service account.</summary>
    public const string ServiceDn = "CN=odc,OU=Service,DC=company,DC=example";

    /// <summary>The password of the service account.</summary>
    public const string ServicePassword = "directory-service-secret";

    /// <summary>The base entry.</summary>
    public const string BaseDn = "OU=People,DC=company,DC=example";

    /// <summary>
    /// The people: the entry and the password.
    /// </summary>
    private readonly ConcurrentDictionary<string, (LdapEntry Entry, string Password)> _people = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The searches.
    /// </summary>
    private readonly ConcurrentQueue<LdapQuery> _searches = new();

    /// <summary>
    /// The passwords sent for people.
    /// </summary>
    private readonly ConcurrentQueue<LdapAccount> _binds = new();

    /// <summary>Gets or sets a value indicating whether nothing is answered.</summary>
    public bool IsDown { get; set; }

    /// <summary>Gets or sets a value indicating whether searches are answered and the passwords of people are not.</summary>
    public bool IsDownForPasswords { get; set; }

    /// <summary>Gets the searches.</summary>
    public IReadOnlyList<LdapQuery> Searches => [.. _searches];

    /// <summary>Gets the names and passwords sent for people, the random ones of the cabinet among them.</summary>
    public IReadOnlyList<LdapAccount> Binds => [.. _binds];

    /// <summary>
    /// The identifier the cabinet keeps of a person.
    /// </summary>
    /// <param name="id">The person's <c>objectGUID</c>.</param>
    /// <returns>The identifier.</returns>
    public static string SubjectOf(Guid id) => $"{LdapSubject.ObjectGuid}:{Convert.ToHexStringLower(id.ToByteArray())}";

    /// <summary>
    /// Adds a person or replaces the one of that name.
    /// </summary>
    /// <param name="name">The name of the entry.</param>
    /// <param name="address">The address.</param>
    /// <param name="password">The password.</param>
    /// <param name="subject">The identifier (null for an entry without one).</param>
    public void Set(string name, string address, string password, string? subject)
    {
        var dn = $"CN={name},{BaseDn}";
        _people[dn] = (new LdapEntry(dn, subject, [address]), password);
    }

    /// <inheritdoc />
    public Task<LdapSearch> FindAsync(LdapServer server, LdapAccount account, LdapQuery query, CancellationToken cancellationToken)
    {
        _searches.Enqueue(query);
        if (IsDown || server.Host != Host)
        {
            return Task.FromResult(new LdapSearch(LdapStatus.Unavailable, []));
        }

        if (account.Name != ServiceDn || account.Password != ServicePassword)
        {
            return Task.FromResult(new LdapSearch(LdapStatus.Refused, []));
        }

        return Task.FromResult(query.BaseDn == BaseDn
            ? new LdapSearch(LdapStatus.Done, _people.Values.Select(static p => p.Entry).Where(e => Matches(e, query)).Take(LdapWire.MaxEntries).ToList())
            : new LdapSearch(LdapStatus.NoBase, []));
    }

    /// <inheritdoc />
    public Task<LdapStatus> BindAsync(LdapServer server, LdapAccount account, CancellationToken cancellationToken)
    {
        _binds.Enqueue(account);
        if (IsDown || IsDownForPasswords)
        {
            return Task.FromResult(LdapStatus.Unavailable);
        }

        return Task.FromResult(_people.TryGetValue(account.Name, out var person) && person.Password == account.Password ? LdapStatus.Done : LdapStatus.Refused);
    }

    /// <summary>
    /// Whether an entry is the one asked for.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="query">The search.</param>
    /// <returns>Whether it matches.</returns>
    private static bool Matches(LdapEntry entry, LdapQuery query)
    {
        if (query.Attribute == query.MailAttribute)
        {
            return entry.Addresses.Contains(Encoding.UTF8.GetString(query.Value.Span), StringComparer.OrdinalIgnoreCase);
        }

        return entry.Subject is not null
            && LdapSubject.Parse(entry.Subject) is { } subject
            && subject.Attribute == query.Attribute
            && query.Value.Span.SequenceEqual(subject.Value);
    }
}
