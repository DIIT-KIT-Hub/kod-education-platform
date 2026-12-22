using System.Text;

namespace ODC.Platform.Infrastructure.Identity.Passwords;

/// <summary>
/// The one form in which a password is hashed, checked and compared (audit AUTH-08; NIST SP 800-63B-4 §3.1.1.2): Unicode
/// NFC. A keyboard of one system types «й» as one character, another one as «и» with a combining breve; without it the
/// same password would be two.
/// </summary>
internal static class PasswordText
{
    /// <summary>
    /// Normalizes a password.
    /// </summary>
    /// <param name="password">The password as typed.</param>
    /// <returns>The password in NFC; one that is no valid Unicode text stays as it is (it only ever equals itself).</returns>
    public static string Normalize(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        try
        {
            return password.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return password;
        }
    }
}
