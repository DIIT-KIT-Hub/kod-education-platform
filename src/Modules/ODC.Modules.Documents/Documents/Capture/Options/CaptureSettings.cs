using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Processing;

namespace ODC.Modules.Documents.Documents.Capture.Options;

/// <summary>
/// Refuses to start with the recognition of scans for proposals on and no service to do it: this process never opens a scan
/// itself.
/// </summary>
/// <param name="processing">The processing service.</param>
internal sealed class CaptureSettings(IOptions<ProcessingOptions> processing) : IValidateOptions<CaptureScanOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, CaptureScanOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !options.Enabled || processing.Value.IsConfigured
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{CaptureScanOptions.SectionName}:Enabled needs Processing:Url: only the processing service recognizes the words of scans.");
    }
}
