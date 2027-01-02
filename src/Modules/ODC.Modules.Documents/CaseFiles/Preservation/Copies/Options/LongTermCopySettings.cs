using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;

/// <summary>
/// Refuses to start with the copies on and no authority to stamp them, or with a format the cabinet does not extend.
/// </summary>
/// <param name="preservation">The settings the copies share with the evidence records.</param>
internal sealed class LongTermCopySettings(IOptions<PreservationOptions> preservation) : IValidateOptions<LongTermCopyOptions>
{
    /// <summary>
    /// The formats there is a builder for (<see cref="HasBuilder"/>). The default setting names PAdES alone: the others are turned on by
    /// the operator, each once a copy was tried with the authority that will stamp them and with the programs that will verify them.
    /// </summary>
    internal static readonly IReadOnlyList<SignatureFormat> Supported = [SignatureFormat.PAdES, SignatureFormat.CAdES, SignatureFormat.XAdES, SignatureFormat.AsicS, SignatureFormat.AsicE];

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, LongTermCopyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        if (FormatsOf(options) is not { Count: > 0 })
        {
            return ValidateOptionsResult.Fail($"{LongTermCopyOptions.SectionName}:Formats must name formats among: {string.Join(", ", Supported)}.");
        }

        return PreservationSettings.AddressOf(preservation.Value) is null
            ? ValidateOptionsResult.Fail($"{LongTermCopyOptions.SectionName}:Enabled needs {PreservationOptions.SectionName}:AuthorityUrl, the http or https address of a time-stamping service by its DNS name.")
            : ValidateOptionsResult.Success;
    }

    /// <summary>
    /// Whether signatures of a supported format and a level are extended: all but an ASiC-E with CAdES inside.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="level">The level, which tells what a container holds.</param>
    /// <returns>Whether they are.</returns>
    internal static bool HasBuilder(SignatureFormat format, string? level) => format != SignatureFormat.AsicE || SignatureChain.InsideOf(level ?? string.Empty) != SignatureFormat.CAdES;

    /// <summary>
    /// Reads the formats of the settings.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The formats, or <see langword="null"/> when one of them is not supported.</returns>
    internal static List<SignatureFormat>? FormatsOf(LongTermCopyOptions options)
    {
        var formats = new List<SignatureFormat>();
        foreach (var text in options.Formats.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var known = Supported.Where(f => string.Equals(f.ToString(), text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (known.Count == 0)
            {
                return null;
            }

            formats.AddRange(known.Except(formats));
        }

        return formats;
    }
}
