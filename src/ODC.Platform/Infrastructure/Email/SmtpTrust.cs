using MailKit.Net.Smtp;
using ODC.Processing.Core.Security;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// Whose certificate a session with the mail server accepts. Without a named authority MailKit's own rules stand: the
/// system's authorities and a revocation check. With one (<c>Email:CertificateAuthorityPath</c>: a mail server of the
/// organization, whose certificate its own authority issued) only a certificate of that authority is accepted, under
/// the server's name, and no revocation is asked for, since such an authority publishes no list: MailKit's check
/// refused every such server with "unable to get certificate CRL" (found with a real Postfix in the stack).
/// </summary>
internal sealed class SmtpTrust : IDisposable
{
    /// <summary>
    /// The authority of this session, when one is named.
    /// </summary>
    private PinnedAuthority? _authority;

    /// <summary>
    /// Holds a client to the named authority; nothing without one.
    /// </summary>
    /// <param name="client">The client, not connected yet.</param>
    /// <param name="path">The file of the authority.</param>
    public void Pin(SmtpClient client, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _authority = PinnedAuthority.Load(path);
        client.CheckCertificateRevocation = false;
        client.ServerCertificateValidationCallback = _authority.ServerCheck();
    }

    /// <inheritdoc />
    public void Dispose() => _authority?.Dispose();
}
