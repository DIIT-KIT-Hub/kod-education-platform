using System.Text;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Ldap.Options;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// Checks the settings of a directory for the administrator who types them: the service account signs in and looks for a
/// person who does not exist. No person's password is sent, so nothing is counted anywhere.
/// </summary>
/// <param name="client">Talks to the directories.</param>
/// <param name="options">The settings of the operator.</param>
internal sealed class DirectoryProbe(ILdapClient client, IOptions<LdapOptions> options)
{
    /// <summary>The code of the refusal of a host the operator does not allow.</summary>
    public const string HostCode = "directory_host";

    /// <summary>The code of the refusal of the service account.</summary>
    public const string CredentialsCode = "directory_credentials";

    /// <summary>The code of the refusal of the base entry.</summary>
    public const string BaseCode = "directory_base";

    /// <summary>
    /// The code of a directory that does not answer; a validation here, since it is the typed address that is judged.
    /// </summary>
    public const string UnreachableCode = "directory_unreachable";

    /// <summary>
    /// Whether the operator lets the server connect to a directory. Asked before anything is sent anywhere.
    /// </summary>
    /// <param name="address">The address of the directory, as it is kept.</param>
    /// <returns>Success, or the refusal.</returns>
    public Result CheckHost(string address)
        => LdapServer.Find(address) is { } server && options.Value.IsAllowedHost(server.Host)
            ? Result.Success()
            : Error.Validation(Texts.T("До цього сервера кабінет не під'єднується: його немає у списку дозволених каталогів, який веде оператор кабінету (Authentication:Ldap:AllowedHosts)."), HostCode);

    /// <summary>
    /// Signs in as the service account and searches.
    /// </summary>
    /// <param name="address">The address of the directory, as it is kept.</param>
    /// <param name="account">The service account.</param>
    /// <param name="directory">The base entry and the attribute.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or what is wrong.</returns>
    public async Task<Result> CheckAsync(string address, LdapAccount account, DirectorySettings directory, CancellationToken cancellationToken)
    {
        var allowed = CheckHost(address);
        if (!allowed.IsSuccess || LdapServer.Find(address) is not { } server)
        {
            return allowed;
        }

        var mail = DirectorySignIn.NameOf(directory.MailAttribute);
        var nobody = Encoding.ASCII.GetBytes($"odc-{Guid.NewGuid():N}@example.invalid");
        var search = await client.FindAsync(server, account, new LdapQuery(directory.BaseDn ?? string.Empty, mail, nobody, mail), cancellationToken);
        return search.Status switch
        {
            LdapStatus.Done => Result.Success(),
            LdapStatus.Refused => Error.Validation(Texts.T("Каталог відповів, але не прийняв службовий обліковий запис: перевірте його DN і пароль."), CredentialsCode),
            LdapStatus.NoBase => Error.Validation(Texts.T("Службовий обліковий запис увійшов, але базового DN у каталозі немає або він недоступний цьому запису."), BaseCode),
            _ => Error.Validation(Texts.T("Каталог не відповів або його сертифікату не можна довіряти. Перевірте адресу й сертифікат; щоб зберегти налаштування без перевірки, вимкніть каталог."), UnreachableCode),
        };
    }
}
