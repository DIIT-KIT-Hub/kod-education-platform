using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Documents.Documents.Verification.Services;

/// <summary>
/// Makes, hides and addresses the public codes of documents. A code is 160 random bits, so nobody guesses one; it is kept
/// encrypted with Data Protection under a purpose of its own and looked up by its SHA-256, so neither the database nor its
/// backup gives an address that works.
/// </summary>
/// <param name="dataProtection">Data Protection.</param>
/// <param name="email">The settings that name the public address of the cabinet.</param>
internal sealed class VerificationCodes(IDataProtectionProvider dataProtection, IOptions<EmailOptions> email)
{
    /// <summary>
    /// The purpose of the encryption.
    /// </summary>
    internal const string Purpose = "ODC.Documents.VerificationCode.v1";

    /// <summary>
    /// The page of the client that shows a document by its code.
    /// </summary>
    private const string PagePath = "/verify/";

    /// <summary>
    /// Protects the codes.
    /// </summary>
    private readonly IDataProtector _protector = dataProtection.CreateProtector(Purpose);

    /// <summary>
    /// Gets the hash no code has (a hash is written in lower case): what is looked up when there is nothing to look up, so
    /// that an unknown organization costs the same question.
    /// </summary>
    public static string HashOfNothing { get; } = new('X', 64);

    /// <summary>
    /// Makes a new code.
    /// </summary>
    /// <returns>The code, without groups.</returns>
    public static string Create() => RandomNumberGenerator.GetString(VerificationAddress.Alphabet, VerificationAddress.CodeLength);

    /// <summary>
    /// The hash a code is looked up by.
    /// </summary>
    /// <param name="code">The code, without groups.</param>
    /// <returns>The SHA-256 (hexadecimal, lower case).</returns>
    public static string HashOf(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(code)));

    /// <summary>
    /// Encrypts a code for the database.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The encrypted code.</returns>
    public string Protect(string code) => _protector.Protect(code);

    /// <summary>
    /// Reads an encrypted code.
    /// </summary>
    /// <param name="encrypted">The encrypted code.</param>
    /// <returns>The code, or <see langword="null"/> when the keys that encrypted it are gone.</returns>
    public string? Unprotect(string encrypted)
    {
        try
        {
            return _protector.Unprotect(encrypted);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>
    /// The public address of a document: what its QR code holds.
    /// </summary>
    /// <param name="organizationCode">The organization's code.</param>
    /// <param name="code">The document's code.</param>
    /// <returns>The address.</returns>
    public string AddressOf(string organizationCode, string code)
        => $"{email.Value.SiteUrl.TrimEnd('/')}{PagePath}{new VerificationAddress(organizationCode, code)}";
}
