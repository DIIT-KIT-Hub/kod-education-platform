using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Outbox;

namespace ODC.Web.Hosting;

/// <summary>
/// The check of the outbox's settings at the start (section <c>Outbox</c>): the workers deliver only what a broker tells
/// them about, so that mode needs one. Without this every reaction would wait for the sweep.
/// </summary>
/// <param name="configuration">The configuration (the broker's own section is checked by <see cref="BrokerSettings"/>).</param>
internal sealed class OutboxSettings(IConfiguration configuration) : IValidateOptions<OutboxOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, OutboxOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!Enum.IsDefined(options.Delivery))
        {
            return ValidateOptionsResult.Fail("Outbox:Delivery must be Inline or Broker.");
        }

        if (options.Delivery == OutboxDeliveryMode.Broker && string.IsNullOrWhiteSpace(configuration[BrokerOptions.HostKey]))
        {
            return ValidateOptionsResult.Fail("Outbox:Delivery=Broker needs Broker:Host: without a broker nobody tells the workers what a request wrote.");
        }

        return ValidateOptionsResult.Success;
    }
}
