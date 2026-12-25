using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// What the outbox and the sender of e-mails share (singleton): the encryption of a message at rest (it may hold an
/// activation code) and the signal that wakes the sender when messages reached the table — only a hint: the sender looks
/// at the table every few seconds anyway. With a broker the signal also wakes the senders of the other processes.
/// </summary>
internal sealed class EmailQueue : IDisposable
{
    /// <summary>
    /// Protects the messages at rest.
    /// </summary>
    private readonly IDataProtector _protector;

    /// <summary>
    /// Tells the other processes of the cabinet, or none.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// The signals of the other processes, or none.
    /// </summary>
    private readonly IDisposable? _subscription;

    /// <summary>
    /// Wakes the sender (at most one wake waits).
    /// </summary>
    private readonly SemaphoreSlim _wake = new(0, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailQueue"/> class.
    /// </summary>
    /// <param name="protection">Data Protection (the messages at rest).</param>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public EmailQueue(IDataProtectionProvider protection, ISignals? signals = null)
    {
        ArgumentNullException.ThrowIfNull(protection);
        _protector = protection.CreateProtector("ODC.EmailOutbox.v1");
        _signals = signals;
        _subscription = signals?.Subscribe(SignalNames.EmailQueued, _ => WakeHere());
    }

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
    /// Tells the senders, of this process and of the others, that messages reached the table.
    /// </summary>
    public void Wake()
    {
        WakeHere();
        _signals?.Publish(SignalNames.EmailQueued);
    }

    /// <summary>
    /// Wakes the sender of this process alone.
    /// </summary>
    public void WakeHere()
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
    public void Dispose()
    {
        _subscription?.Dispose();
        _wake.Dispose();
    }
}
