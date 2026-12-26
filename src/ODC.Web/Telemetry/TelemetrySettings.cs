using Microsoft.Extensions.Options;

namespace ODC.Web.Telemetry;

/// <summary>
/// The check of the collector's addresses at the start: outside Development a collector on another machine is reached over
/// https alone. The logs name people by identifiers, addresses and what they did, the traces the statements, and every
/// export carries the collector's key in its headers (like <c>DatabaseTransport</c> for PostgreSQL). A refusal names the
/// variable, never its value.
/// </summary>
/// <param name="environment">The host environment.</param>
/// <param name="configuration">The configuration.</param>
internal sealed class TelemetrySettings(IHostEnvironment environment, IConfiguration configuration) : IValidateOptions<TelemetryOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, TelemetryOptions options)
        => OtlpSettings.RefusalOf(configuration, environment.IsDevelopment()) is { } refusal ? ValidateOptionsResult.Fail(refusal) : ValidateOptionsResult.Success;
}
