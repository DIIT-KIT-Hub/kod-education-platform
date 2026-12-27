using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.SharedKernel.Access;

namespace ODC.Platform.UnitTests.Infrastructure.Maintenance;

/// <summary>
/// The bypass of a maintenance (ADR 0011): the cookie counts only for the account, the sign-in and the window it was given
/// for, beside a token with <c>administration.all</c>, and whatever else a browser sends is no bypass and no failure.
/// </summary>
public sealed class MaintenanceBypassTests
{
    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 27, 20, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The administrator.
    /// </summary>
    private static readonly Guid Administrator = Guid.NewGuid();

    /// <summary>
    /// Their sign-in.
    /// </summary>
    private static readonly Guid SignIn = Guid.NewGuid();

    /// <summary>
    /// The open window.
    /// </summary>
    private readonly MaintenanceSnapshot _window = Open();

    /// <summary>
    /// The bypass.
    /// </summary>
    private readonly MaintenanceBypass _bypass = new(new EphemeralDataProtectionProvider());

    [Fact]
    public void The_bypass_opens_the_window_for_the_sign_in_that_turned_it_on()
    {
        Assert.True(_bypass.IsOn(Request(Administrator, SignIn, CookieOf(_window)), _window));
    }

    [Fact]
    public void Another_account_sign_in_or_window_has_no_bypass()
    {
        var cookie = CookieOf(_window);

        Assert.False(_bypass.IsOn(Request(Guid.NewGuid(), SignIn, cookie), _window));
        Assert.False(_bypass.IsOn(Request(Administrator, Guid.NewGuid(), cookie), _window));
        Assert.False(_bypass.IsOn(Request(Administrator, SignIn, cookie), Open()));
        Assert.False(_bypass.IsOn(Request(Administrator, SignIn, cookie), MaintenanceSnapshot.None));
    }

    [Fact]
    public void Without_the_permission_in_the_token_there_is_no_bypass()
    {
        Assert.False(_bypass.IsOn(Request(Administrator, SignIn, CookieOf(_window), Permissions.Users.Manage), _window));
    }

    [Fact]
    public void Neither_an_anonymous_request_nor_an_API_key_has_a_bypass()
    {
        var cookie = CookieOf(_window);
        var anonymous = new DefaultHttpContext();
        anonymous.Request.Headers.Cookie = $"{MaintenanceBypass.CookieName}={cookie}";
        var key = Request(Administrator, SignIn, cookie);
        key.User = new ClaimsPrincipal(new ClaimsIdentity([.. key.User.Claims, new Claim(ApiKeyDefaults.KeyClaim, Guid.NewGuid().ToString())], ApiKeyDefaults.AuthenticationScheme));

        Assert.False(_bypass.IsOn(anonymous, _window));
        Assert.False(_bypass.IsOn(key, _window));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbled")]
    [InlineData("CfDJ8AAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("%00%ff")]
    public void A_cookie_the_cabinet_did_not_write_is_no_bypass(string? cookie)
    {
        Assert.False(_bypass.IsOn(Request(Administrator, SignIn, cookie), _window));
    }

    [Fact]
    public void A_cookie_of_another_cabinet_is_no_bypass()
    {
        var other = new MaintenanceBypass(new EphemeralDataProtectionProvider());

        Assert.False(other.IsOn(Request(Administrator, SignIn, CookieOf(_window)), _window));
    }

    [Fact]
    public void The_cookie_is_the_sites_own_and_lives_at_most_twelve_hours()
    {
        var context = Request(Administrator, SignIn, cookie: null);

        _bypass.Begin(context, _window.WindowId!.Value);

        var written = Assert.Single(context.Response.Headers.SetCookie)!;
        Assert.StartsWith("__Host-Http-odc.maintenance=", written, StringComparison.Ordinal);
        foreach (var attribute in (string[])["path=/", "secure", "httponly", "samesite=strict", "max-age=43200"])
        {
            Assert.Contains("; " + attribute, written, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain("domain=", written, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Administrator.ToString("N"), written, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_request_that_turns_the_bypass_on_or_off_sees_it_at_once()
    {
        var context = Request(Administrator, SignIn, cookie: null);
        Assert.False(_bypass.IsOn(context, _window));

        _bypass.Begin(context, _window.WindowId!.Value);
        Assert.True(_bypass.IsOn(context, _window));

        MaintenanceBypass.End(context);
        Assert.False(_bypass.IsOn(context, _window));
        var deleted = context.Response.Headers.SetCookie[^1]!;
        Assert.StartsWith("__Host-Http-odc.maintenance=;", deleted, StringComparison.Ordinal);
        Assert.Contains("; secure", deleted, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_first_answer_stands_after_the_permissions_were_replaced()
    {
        var context = Request(Administrator, SignIn, CookieOf(_window));
        Assert.True(_bypass.IsOn(context, _window));

        // OrganizationMiddleware gives the request the permissions of the chosen organization.
        context.User = Request(Administrator, SignIn, cookie: null, Permissions.Documents.View).User;

        Assert.True(_bypass.IsOn(context, _window));
        Assert.False(_bypass.IsOn(context, Open()));
    }

    [Fact]
    public void A_request_without_a_sign_in_cannot_turn_it_on()
    {
        Assert.Throws<InvalidOperationException>(() => _bypass.Begin(new DefaultHttpContext(), Guid.NewGuid()));
    }

    /// <summary>
    /// A window that has begun.
    /// </summary>
    /// <returns>The state a process has of it.</returns>
    private static MaintenanceSnapshot Open()
        => new(new MaintenanceWindow(MaintenanceMode.Full, Now, Now.AddHours(1), Now, false, null, null, null, Now, TimeSpan.FromHours(72)));

    /// <summary>
    /// A request of a signed-in person.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="signIn">The sign-in.</param>
    /// <param name="cookie">The cookie of the bypass, if any.</param>
    /// <param name="permission">The permission in the token.</param>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Request(Guid account, Guid signIn, string? cookie, string permission = Permissions.Administration.AllOrganizations)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(AppClaimTypes.Subject, account.ToString()),
                    new Claim(AppClaimTypes.SessionId, signIn.ToString()),
                    new Claim(AppClaimTypes.Permission, permission),
                ],
                "Jwt")),
        };
        if (cookie is not null)
        {
            context.Request.Headers.Cookie = $"{MaintenanceBypass.CookieName}={cookie}";
        }

        return context;
    }

    /// <summary>
    /// Turns the bypass on for the administrator.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>The value of the cookie the browser keeps.</returns>
    private string CookieOf(MaintenanceSnapshot window)
    {
        var context = Request(Administrator, SignIn, cookie: null);
        _bypass.Begin(context, window.WindowId!.Value);
        return context.Response.Headers.SetCookie[0]!.Split(';')[0][(MaintenanceBypass.CookieName.Length + 1)..];
    }
}
