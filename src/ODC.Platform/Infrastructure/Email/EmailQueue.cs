using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// What the outbox and the sender of e-mails share (singleton): the encryption of a message at rest (it may hold an
/// activation code) and the signal that wakes the sender when messages reached the table — only a hint: the sender looks
/// at the table every few seconds anyway, and another server is woken by nothing but that.
/// </summary>
/// <param name="protection">Data Protection (the messages at rest).</param>
internal sealed class EmailQueue(IDataProtectionProvider protection) : IDisposable
{
    /// <summary>
    /// Protects the messages at rest.
    /// </summary>
    private readonly IDataProtector _protector = protection.CreateProtector("ODC.EmailOutbox.v1");

    /// <summary>
    /// Wakes the sender (at most one wake waits).
    /// </summary>
    private readonly SemaphoreSlim _wake = new(0, 1);

    /// <summary>
    /// The message encrypted for the table.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The payload.</returns>
    public byte[] Seal(EmailMessage message) => _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(message));

    /// <summary>
    /// The message of a payload.
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The message.</returns>
    public EmailMessage Open(byte[] payload) => JsonSerializer.Deserialize<EmailMessage>(_protector.Unprotect(payload))
        ?? throw new InvalidDataException("An empty e-mail in the outbox.");

    /// <summary>
    /// Tells the sender that messages reached the table.
    /// </summary>
    public void Wake()
    {
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // A wake is already waiting.
        }
    }

    /// <summary>
    /// Waits for a wake or the end of a pause.
    /// </summary>
    /// <param name="pause">The longest wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when woken, false when the pause ended.</returns>
    public Task<bool> WaitAsync(TimeSpan pause, CancellationToken cancellationToken) => _wake.WaitAsync(pause, cancellationToken);

    /// <inheritdoc />
    public void Dispose() => _wake.Dispose();
}
