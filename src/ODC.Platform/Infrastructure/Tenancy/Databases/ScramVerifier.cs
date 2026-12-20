using System.Security.Cryptography;
using System.Text;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The SCRAM-SHA-256 verifier of a password as PostgreSQL stores it (RFC 5802, RFC 7677):
/// <c>SCRAM-SHA-256$&lt;iterations&gt;:&lt;salt&gt;$&lt;StoredKey&gt;:&lt;ServerKey&gt;</c>. A role's password is set
/// with its verifier, so the password itself never appears in a command (the server's statement log, a trace).
/// PostgreSQL keeps a value of this form as it is, whatever <c>password_encryption</c> says.
/// </summary>
internal static class ScramVerifier
{
    /// <summary>
    /// The iterations (PostgreSQL's default).
    /// </summary>
    public const int Iterations = 4096;

    /// <summary>
    /// The verifier of a password (a random salt each time).
    /// </summary>
    /// <param name="password">The password (ASCII: the generated passwords need no SASLprep).</param>
    /// <returns>The verifier.</returns>
    public static string Of(string password) => Of(password, RandomNumberGenerator.GetBytes(16));

    /// <summary>
    /// The verifier of a password with a given salt.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <param name="salt">The salt.</param>
    /// <returns>The verifier.</returns>
    internal static string Of(string password, byte[] salt)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(salt);
#pragma warning disable S5344 // PostgreSQL's own number: the passwords are 256 random bits, which no iterations strengthen.
        var salted = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, Iterations, HashAlgorithmName.SHA256, 32);
#pragma warning restore S5344
        var clientKey = HMACSHA256.HashData(salted, "Client Key"u8);
        var storedKey = SHA256.HashData(clientKey);
        var serverKey = HMACSHA256.HashData(salted, "Server Key"u8);
        return $"SCRAM-SHA-256${Iterations}:{Convert.ToBase64String(salt)}${Convert.ToBase64String(storedKey)}:{Convert.ToBase64String(serverKey)}";
    }
}
