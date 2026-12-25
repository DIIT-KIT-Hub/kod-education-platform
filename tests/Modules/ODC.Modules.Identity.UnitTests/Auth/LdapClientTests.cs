using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Ldap.Options;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Modules.Identity.UnitTests.Support;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// The LDAP client against a directory over real TLS: it sends a password only to an allowed host whose certificate is
/// trusted and names it, follows nobody elsewhere, and takes anything it cannot read for "no answer".
/// </summary>
public sealed class LdapClientTests : IDisposable
{
    /// <summary>
    /// The account of the tests.
    /// </summary>
    private static readonly LdapAccount Account = new("CN=odc,DC=company,DC=example", "service-secret-1");

    /// <summary>
    /// The search of the tests.
    /// </summary>
    private static readonly LdapQuery Query = new("DC=company,DC=example", "mail", "person@company.example"u8.ToArray(), "mail");

    /// <summary>
    /// The folder of the trusted certificates.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The log.
    /// </summary>
    private readonly RecordingLogger<LdapClient> _log = new();

    /// <summary>Gets the test's token.</summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task It_finds_a_person_and_checks_their_password(bool usesStartTls)
    {
        await using var server = new LdapTestServer(usesStartTls);
        var id = Guid.NewGuid();
        server.OnSearch = number =>
        [
            LdapTestServer.Entry(number, "CN=Person,DC=company,DC=example", ("mail", Encoding.UTF8.GetBytes("Person@company.example")), ("objectGUID", id.ToByteArray())),
            LdapTestServer.Reference(number, "ldap://elsewhere.example/DC=other"),
            LdapTestServer.Result(number, LdapWire.SearchDone, 0),
        ];
        var client = Create(server);

        var found = await client.FindAsync(ServerOf(server), Account, Query, Token);

        Assert.Equal(LdapStatus.Done, found.Status);
        var entry = Assert.Single(found.Entries);
        Assert.Equal("CN=Person,DC=company,DC=example", entry.Dn);
        Assert.Equal(FakeDirectory.SubjectOf(id), entry.Subject);
        Assert.Equal(["Person@company.example"], entry.Addresses);
        Assert.Equal(LdapStatus.Done, await client.BindAsync(ServerOf(server), new LdapAccount(entry.Dn, "пароль"), Token));
        Assert.Equal([(Account.Name, Account.Password), (entry.Dn, "пароль")], server.Binds);

        // The reference to another server was not followed: one connection for the search, one for the password.
        Assert.Equal(2, server.Connections);
        Assert.Empty(_log.Messages);
    }

    [Fact]
    public async Task A_certificate_nobody_trusts_gets_no_password()
    {
        await using var server = new LdapTestServer();
        var client = Create(server, isTrusted: false);

        Assert.Equal(LdapStatus.Unavailable, await client.BindAsync(ServerOf(server), Account, Token));
        Assert.Empty(server.Binds);
        AssertLogTellsNoSecret(LdapTestServer.Host);
    }

    [Fact]
    public async Task A_trusted_certificate_of_another_host_gets_no_password()
    {
        await using var server = new LdapTestServer();
        var client = Create(server, "dc2.company.example");

        Assert.Equal(LdapStatus.Unavailable, await client.BindAsync(new LdapServer("dc2.company.example", UsesStartTls: false), Account, Token));
        Assert.Empty(server.Binds);
        AssertLogTellsNoSecret("certificate");
    }

    [Fact]
    public async Task A_host_the_operator_did_not_allow_is_not_even_connected_to()
    {
        await using var server = new LdapTestServer();
        var client = Create(server);

        Assert.Equal(LdapStatus.Unavailable, await client.BindAsync(new LdapServer("dc2.company.example", UsesStartTls: false), Account, Token));
        Assert.Equal(LdapStatus.Unavailable, (await client.FindAsync(new LdapServer("dc2.company.example", UsesStartTls: false), Account, Query, Token)).Status);
        Assert.Equal(0, server.Connections);
    }

    [Fact]
    public async Task Without_TLS_nothing_is_sent()
    {
        await using var server = new LdapTestServer(usesStartTls: true) { StartTlsCode = 52 };

        Assert.Equal(LdapStatus.Unavailable, await Create(server).BindAsync(ServerOf(server), Account, Token));
        Assert.Empty(server.Binds);
    }

    [Theory]
    [InlineData(49, true)]
    [InlineData(53, true)]
    [InlineData(51, false)]
    [InlineData(10, false)]
    public async Task Only_a_plain_success_is_a_right_password(int code, bool isRefusal)
    {
        var expected = isRefusal ? LdapStatus.Refused : LdapStatus.Unavailable;
        await using var server = new LdapTestServer { BindCode = code };
        var client = Create(server);

        Assert.Equal(expected, await client.BindAsync(ServerOf(server), Account, Token));
        Assert.Equal(expected, (await client.FindAsync(ServerOf(server), Account, Query, Token)).Status);
    }

    [Fact]
    public async Task Two_people_are_told_from_one_even_when_the_directory_cuts_the_answer()
    {
        await using var server = new LdapTestServer
        {
            OnSearch = static id =>
            [
                LdapTestServer.Entry(id, "CN=A,DC=company,DC=example"),
                LdapTestServer.Entry(id, "CN=B,DC=company,DC=example"),
                LdapTestServer.Result(id, LdapWire.SearchDone, 4),
            ],
        };

        var found = await Create(server).FindAsync(ServerOf(server), Account, Query, Token);

        Assert.Equal(LdapStatus.Done, found.Status);
        Assert.Equal(2, found.Entries.Count);
    }

    [Fact]
    public async Task A_referral_and_a_missing_base_are_no_people()
    {
        await using var server = new LdapTestServer { OnSearch = static id => [LdapTestServer.Result(id, LdapWire.SearchDone, 10)] };
        var client = Create(server);
        Assert.Equal(LdapStatus.NoBase, (await client.FindAsync(ServerOf(server), Account, Query, Token)).Status);

        server.OnSearch = static id => [LdapTestServer.Result(id, LdapWire.SearchDone, 32)];
        Assert.Equal(LdapStatus.NoBase, (await client.FindAsync(ServerOf(server), Account, Query, Token)).Status);
    }

    [Fact]
    public async Task What_cannot_be_read_is_no_answer()
    {
        IReadOnlyList<Func<int, byte[]>> hostile =
        [
            // Two gigabytes announced, an indefinite length, an answer to another request, not LDAP at all.
            static _ => [0x30, 0x84, 0x7F, 0xFF, 0xFF, 0xFF],
            static _ => [0x30, 0x80, 0x00, 0x00],
            static id => LdapTestServer.Result(id + 1, LdapWire.SearchDone, 0),
            static _ => [0x30, 0x03, 0x02, 0x01, 0x02],
            static id => LdapTestServer.Result(id, LdapWire.BindResponse, 0),
        ];
        await using var server = new LdapTestServer();
        var client = Create(server);
        foreach (var answer in hostile)
        {
            server.OnSearch = id => [answer(id)];
            Assert.Equal(LdapStatus.Unavailable, (await client.FindAsync(ServerOf(server), Account, Query, Token)).Status);
        }

        AssertLogTellsNoSecret(LdapTestServer.Host);
    }

    [Fact]
    public async Task Silence_ends_at_the_deadline()
    {
        await using var server = new LdapTestServer { OnSearch = null };

        Assert.Equal(LdapStatus.Unavailable, (await Create(server).FindAsync(ServerOf(server), Account, Query, Token)).Status);
        AssertLogTellsNoSecret("in time");
    }

    /// <summary>
    /// The server as the cabinet addresses it.
    /// </summary>
    /// <param name="server">The server.</param>
    /// <returns>Its address.</returns>
    private static LdapServer ServerOf(LdapTestServer server) => new(LdapTestServer.Host, server.UsesStartTls);

    /// <summary>
    /// Creates the client.
    /// </summary>
    /// <param name="server">The server its connections reach.</param>
    /// <param name="allowedHost">The host the operator allows.</param>
    /// <param name="isTrusted">Whether the operator trusts the server's certificate.</param>
    /// <returns>The client.</returns>
    private LdapClient Create(LdapTestServer server, string allowedHost = LdapTestServer.Host, bool isTrusted = true)
    {
        var settings = new LdapOptions { AllowedHosts = [allowedHost], Timeout = TimeSpan.FromSeconds(5) };
        if (server.OnSearch is null)
        {
            settings.Timeout = TimeSpan.FromSeconds(1);
        }

        if (isTrusted)
        {
            var file = Path.Combine(_folder.Path, "directory.pem");
            File.WriteAllText(file, server.CertificatePem);
            settings.TrustedCertificates = [file];
        }

        var options = Options.Create(settings);
        return new LdapClient(options, new LdapTrust(options), new LogThrottle(new FakeTimeProvider()), _log) { ListensAt = ("127.0.0.1", server.Port) };
    }

    /// <summary>
    /// Checks that the failure was logged, and without the password.
    /// </summary>
    /// <param name="reason">A part of the line.</param>
    private void AssertLogTellsNoSecret(string reason)
    {
        Assert.Contains(_log.Messages, m => m.Contains(reason, StringComparison.Ordinal));
        Assert.All(_log.Messages, static m => Assert.DoesNotContain(Account.Password, m, StringComparison.Ordinal));
    }
}
