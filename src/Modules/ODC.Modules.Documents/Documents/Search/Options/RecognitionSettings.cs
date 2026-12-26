using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Processing;

namespace ODC.Modules.Documents.Documents.Search.Options;

/// <summary>
/// Refuses to start with the recognition on and no service to do it: this process never opens a scan itself.
/// </summary>
/// <param name="processing">The processing service.</param>
internal sealed class RecognitionSettings(IOptions<ProcessingOptions> processing) : IValidateOptions<RecognitionOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, RecognitionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !options.Enabled || processing.Value.IsConfigured
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"{RecognitionOptions.SectionName}:Enabled needs Processing:Url: only the processing service recognizes the words of scans.");
    }
}
