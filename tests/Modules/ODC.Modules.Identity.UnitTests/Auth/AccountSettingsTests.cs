using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Identity.Auth.Commands.ChangePassword;
using ODC.Modules.Identity.Auth.Commands.SetLanguage;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// The account settings a signed-in user changes: the password and the interface language. (The sign-in steps run
/// through the sign-in manager and the HTTP context and are covered by the integration tests.)
/// </summary>
public sealed class AccountSettingsTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The identity service the tests script.
    /// </summary>
    private readonly ScriptedIdentity _identity;

    /// <summary>
    /// The recorded audit events.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountSettingsTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class (emptied for every test).</param>
    public AccountSettingsTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
        _identity = new ScriptedIdentity(_world.Master);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_password_changes_through_the_identity_rules_and_is_audited()
    {
        var result = await As(_world.EmployeeA).SendAsync(new ChangePasswordCommand("Old-password-1", "New-password-2"));

        Assert.True(result.IsSuccess);
        Assert.Contains($"ChangePassword {_world.EmployeeA.Email}", _identity.Calls);
        Assert.Contains(AuditActions.PasswordChanged, _audit.Actions());

        // Audit AUTH-03: the owner hears of it.
        var notice = Assert.Single(_world.Emails.Sent);
        Assert.Equal((_world.EmployeeA.Email, "Пароль до КОД змінено"), (notice.To, notice.Subject));
        Assert.Contains("https://odc.test/profile/security", notice.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_password_changes_only_after_a_fresh_confirmation()
    {
        // Review SF-6: a session left open and the password alone were enough.
        var person = _world.As(_world.EmployeeA, services =>
        {
            _identity.Register(services);
            services.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = false });
        });

        var result = await person.SendAsync(new ChangePasswordCommand("Old-password-1", "New-password-2"));

        Assert.Equal((ErrorType.Forbidden, RequiresStepUpAttribute.ErrorCode), (result.Failure(), result.Error?.Code));
        Assert.Empty(_identity.Calls);
    }

    [Fact]
    public async Task The_new_password_must_differ_from_the_current_one()
    {
        var result = await As(_world.EmployeeA).SendAsync(new ChangePasswordCommand("Same-password-1", "Same-password-1"));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Empty(_identity.Calls);
    }

    [Fact]
    public async Task A_refused_password_is_reported_and_not_audited()
    {
        _identity.Outcome = Error.Validation("Неправильний поточний пароль.");

        var result = await As(_world.EmployeeA).SendAsync(new ChangePasswordCommand("Wrong-password-1", "New-password-2"));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.DoesNotContain(AuditActions.PasswordChanged, _audit.Actions());
        Assert.Empty(_world.Emails.Sent);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("uk")]
    public async Task The_language_is_saved_in_the_profile(string language)
    {
        Assert.True((await As(_world.EmployeeA).SendAsync(new SetLanguageCommand(language))).IsSuccess);

        Assert.Equal(language, _world.Master.Users.Single(u => u.Id == _world.EmployeeA.Id).Language);
    }

    [Fact]
    public async Task An_unknown_language_is_refused()
    {
        var result = await As(_world.EmployeeA).SendAsync(new SetLanguageCommand("de"));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Null(_world.Master.Users.Single(u => u.Id == _world.EmployeeA.Id).Language);
    }

    /// <summary>
    /// The services of a user with the scripted identity service and the recorded audit.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user) => _world.As(user, services =>
    {
        _identity.Register(services);
        _audit.Register(services);
    });
}
