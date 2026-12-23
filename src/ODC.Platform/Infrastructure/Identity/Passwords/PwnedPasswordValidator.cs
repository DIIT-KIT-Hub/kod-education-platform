using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Infrastructure.Identity.Passwords;

/// <summary>
/// Rejects passwords that appear in known data breaches (OWASP ASVS 2.1.7), using the k-anonymity range API of
/// Have I Been Pwned: only the first five characters of the password's SHA-1 hash leave the server, and responses are
/// padded so the request does not reveal the result. When the service is unreachable the check is skipped (logged),
/// so an outage does not block password changes: <see cref="CommonPasswordValidator"/> asks nobody and always checks.
/// The answer about the last password is remembered for the scope, so a caller may ask before it opens a transaction and
/// the check Identity makes inside it waits for no other server while the account's row is locked.
/// </summary>
/// <param name="clientFactory">The HTTP client factory.</param>
/// <param name="options">The options.</param>
/// <param name="logger">The logger.</param>
/// <param name="httpContextAccessor">The current request (its cancellation token), if any.</param>
internal sealed partial class PwnedPasswordValidator(
    IHttpClientFactory clientFactory,
    IOptions<PasswordSecurityOptions> options,
    ILogger<PwnedPasswordValidator> logger,
    IHttpContextAccessor httpContextAccessor) : IPasswordValidator<User>
{
    /// <summary>
    /// The named HTTP client.
    /// </summary>
    public const string HttpClientName = "pwned-passwords";

    /// <summary>
    /// The hash of the last password checked in this scope and whether it is in a breach (an unavailable service: no).
    /// </summary>
    private (string Hash, bool Breached)? _last;

    /// <inheritdoc />
    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The range API is keyed by SHA-1 prefixes; the hash is a lookup key, not a security control.")]
    public async Task<IdentityResult> ValidateAsync(UserManager<User> manager, User user, string? password)
    {
        var settings = options.Value;
        if (!settings.CheckBreachedPasswords || string.IsNullOrEmpty(password))
        {
            return IdentityResult.Success;
        }

        // The validator interface takes no token: the request's own one stops the lookup when the client gives up.
        var aborted = httpContextAccessor.HttpContext?.RequestAborted ?? CancellationToken.None;
#pragma warning disable S4790 // The service's lookup is by SHA-1; nothing is protected by it.
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(PasswordText.Normalize(password))));
#pragma warning restore S4790
        if (_last is not { } last || !string.Equals(last.Hash, hash, StringComparison.Ordinal))
        {
            last = (hash, await IsBreachedAsync(settings, hash, aborted));
            _last = last;
        }

        return last.Breached
            ? IdentityResult.Failed(new IdentityError
            {
                Code = "PasswordBreached",
                Description = Texts.T("Цей пароль трапляється у відомих витоках даних. Оберіть інший."),
            })
            : IdentityResult.Success;
    }

    /// <summary>
    /// Logs a skipped check.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Breached password check skipped: the service is unavailable")]
    private static partial void LogUnavailable(ILogger logger, Exception exception);

    /// <summary>
    /// Asks the service whether a password is in a breach.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <param name="hash">The password's hash.</param>
    /// <param name="aborted">Cancelled when the client gives up.</param>
    /// <returns>Whether it is; <see langword="false"/> while the service is unavailable.</returns>
    private async Task<bool> IsBreachedAsync(PasswordSecurityOptions settings, string hash, CancellationToken aborted)
    {
        var (prefix, suffix) = (hash[..5], hash[5..]);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(settings.BreachedPasswordsApi, prefix));
            request.Headers.Add("Add-Padding", "true");
            using var response = await clientFactory.CreateClient(HttpClientName).SendAsync(request, aborted);
            response.EnsureSuccessStatusCode();

            using var reader = new StringReader(await response.Content.ReadAsStringAsync(aborted));
            while (await reader.ReadLineAsync(aborted) is { } line)
            {
                var separator = line.IndexOf(':', StringComparison.Ordinal);
                if (separator == suffix.Length
                    && line.AsSpan(0, separator).Equals(suffix, StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(line.AsSpan(separator + 1), CultureInfo.InvariantCulture, out var count)
                    && count > 0)
                {
                    return true;
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is TaskCanceledException && !aborted.IsCancellationRequested))
        {
            LogUnavailable(logger, exception);
        }

        return false;
    }
}
