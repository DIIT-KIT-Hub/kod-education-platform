using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The address the cabinet knows a visitor by when a reverse proxy stands in front of it (review R4-C06): the one a trusted
/// proxy names in <c>X-Forwarded-For</c>, and never one a stranger writes there. Read from the audit trail, so the whole
/// pipeline is held to it: the header is read before anything that asks for the address. The proxies of the settings are
/// tested by <c>TrustedProxyTests</c> of the host's unit tests; here the loopback is the trusted one.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class ForwardedAddressTests(OdcApplication app)
{
    [Fact]
    public async Task A_trusted_proxy_names_the_visitor()
    {
        await FailToSignInAsync("127.0.0.1", "203.0.113.41");

        Assert.Equal(1, await FailuresFromAsync("203.0.113.41"));
    }

    [Fact]
    public async Task What_a_visitor_wrote_in_front_of_the_proxys_own_word_names_nobody()
    {
        await FailToSignInAsync("127.0.0.1", "203.0.113.42, 203.0.113.43");

        Assert.Equal(0, await FailuresFromAsync("203.0.113.42"));
        Assert.Equal(1, await FailuresFromAsync("203.0.113.43"));
    }

    [Fact]
    public async Task The_header_of_a_stranger_is_ignored()
    {
        await FailToSignInAsync("198.51.100.44", "203.0.113.44");

        Assert.Equal(0, await FailuresFromAsync("203.0.113.44"));
        Assert.Equal(1, await FailuresFromAsync("198.51.100.44"));
    }

    /// <summary>
    /// Tries to sign in to an account that does not exist, which the audit records with the address of whoever tried.
    /// </summary>
    /// <param name="sender">Who connects to the server.</param>
    /// <param name="forwarded">The <c>X-Forwarded-For</c> they send.</param>
    /// <returns>A task.</returns>
    private async Task FailToSignInAsync(string sender, string forwarded)
    {
        using var client = app.CreateApiClient();
        client.Http.DefaultRequestHeaders.Remove(ClientAddressStartupFilter.HeaderName);
        client.Http.DefaultRequestHeaders.Add(ClientAddressStartupFilter.HeaderName, sender);
        client.Http.DefaultRequestHeaders.Add("X-Forwarded-For", forwarded);

        using var refused = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto($"nobody-{Guid.NewGuid():N}@odc.local", "Not-The-Password-1", RememberMe: false));

        await ApiClient.ExpectAsync(refused, HttpStatusCode.BadRequest);
    }

    /// <summary>
    /// Counts the failed sign-ins the platform's trail holds under an address (no other test uses these).
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The number.</returns>
    private Task<int> FailuresFromAsync(string address)
        => app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries
            .CountAsync(e => e.IpAddress == address && e.Action == AuditActions.SignInFailed, TestContext.Current.CancellationToken));
}
