using Microsoft.AspNetCore.Identity;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Identity.Passwords;

/// <summary>
/// Rejects a password made of a few common words, sequences, years or names (audit AUTH-10): the server's own check, which
/// works when the service of breached passwords does not answer or is not asked (<see cref="PwnedPasswordValidator"/>).
/// Beside the list it knows what a guesser of this very account would try first: the person's name and address and the
/// names and codes of the organizations.
/// </summary>
/// <param name="passwords">The common passwords.</param>
/// <param name="organizations">The registry of organizations.</param>
/// <param name="httpContextAccessor">The current request (its cancellation token), if any.</param>
internal sealed class CommonPasswordValidator(CommonPasswords passwords, OrganizationRegistry organizations, IHttpContextAccessor httpContextAccessor) : IPasswordValidator<User>
{
    /// <summary>
    /// The shortest word of an organization's name that is looked for («та», «для» are words of any phrase).
    /// </summary>
    private const int ShortestNameWord = 4;

    /// <inheritdoc />
    public async Task<IdentityResult> ValidateAsync(UserManager<User> manager, User user, string? password)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (string.IsNullOrEmpty(password))
        {
            return IdentityResult.Success;
        }

        var known = await organizations.GetAllAsync(httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None);
        var context = WordsOf(user.FullName)
            .Concat(WordsOf(user.Email))
            .Concat(known.Select(static o => o.Code))
            .Concat(known.SelectMany(static o => WordsOf(o.Name)).Where(static w => w.Length >= ShortestNameWord));
        return passwords.Contains(password, context)
            ? IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordCommon",
                Description = Texts.T("Цей пароль легко вгадати: він складається з поширених слів, послідовностей, років чи імен. Оберіть довшу фразу."),
            })
            : IdentityResult.Success;
    }

    /// <summary>
    /// Splits a name or an address into its words.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The words.</returns>
    private static string[] WordsOf(string? text)
        => new string([.. (text ?? string.Empty).Select(static c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
