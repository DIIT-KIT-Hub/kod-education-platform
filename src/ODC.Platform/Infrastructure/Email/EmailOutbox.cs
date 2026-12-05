using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// The outbox of e-mails: <see cref="Enqueue"/> never blocks a request and never drops a message (an unbounded
/// channel); <see cref="SmtpEmailSender"/> moves the queued messages into the master table <c>email_outbox</c> within
/// moments (encrypted: a message may hold an activation code) and sends from there with retries, so a restart, a full
/// mail server or ten thousand invitations of an import lose nothing. A stop moves what is still queued into the table
/// before the process ends.
/// </summary>
/// <param name="options">The e-mail settings.</param>
/// <param name="protection">Data Protection (the messages at rest).</param>
/// <param name="logger">The logger.</param>
internal sealed partial class EmailOutbox(IOptions<EmailOptions> options, IDataProtectionProvider protection, ILogger<EmailOutbox> logger) : IEmailOutbox
{
    /// <summary>
    /// The queued messages not yet in the table.
    /// </summary>
    private readonly Channel<EmailMessage> _queue = Channel.CreateUnbounded<EmailMessage>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>
    /// Protects the messages at rest.
    /// </summary>
    private readonly IDataProtector _protector = protection.CreateProtector("ODC.EmailOutbox.v1");

    /// <inheritdoc />
    public bool IsEnabled => options.Value.IsConfigured;

    /// <summary>
    /// Gets the queued messages for the sender.
    /// </summary>
    internal ChannelReader<EmailMessage> Reader => _queue.Reader;

    /// <inheritdoc />
    public void Enqueue(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!IsEnabled)
        {
            LogDisabled(logger);
            return;
        }

        _queue.Writer.TryWrite(message);
    }

    /// <summary>
    /// Puts messages back in the queue (the table did not take them).
    /// </summary>
    /// <param name="messages">The messages.</param>
    internal void Requeue(IEnumerable<EmailMessage> messages)
    {
        foreach (var message in messages)
        {
            _queue.Writer.TryWrite(message);
        }
    }

    /// <summary>
    /// The message encrypted for the table.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The payload.</returns>
    internal byte[] Seal(EmailMessage message) => _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(message));

    /// <summary>
    /// The message of a payload.
    /// </summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The message.</returns>
    internal EmailMessage Open(byte[] payload) => JsonSerializer.Deserialize<EmailMessage>(_protector.Unprotect(payload))
        ?? throw new InvalidDataException("An empty e-mail in the outbox.");

    /// <summary>
    /// Logs a message that was not queued.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "E-mail is not configured (Email:Host, Email:FromAddress); an e-mail was not sent")]
    private static partial void LogDisabled(ILogger logger);
}
