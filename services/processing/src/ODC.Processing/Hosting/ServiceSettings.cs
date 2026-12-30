using System.ComponentModel.DataAnnotations;
using ODC.Processing.Options;

namespace ODC.Processing.Hosting;

/// <summary>
/// The settings of the service, read and checked before anything else happens.
/// </summary>
/// <param name="Tls">The mutual TLS.</param>
/// <param name="Images">The encoding of images.</param>
/// <param name="Conversion">The conversion of documents.</param>
/// <param name="Recognition">The reading of scans.</param>
/// <param name="Workbooks">The reading of tables.</param>
/// <param name="Logs">The log.</param>
internal sealed record ServiceSettings(TlsOptions Tls, ImageOptions Images, ConversionOptions Conversion, RecognitionOptions Recognition, WorkbookOptions Workbooks, LogOptions Logs)
{
    /// <summary>
    /// Reads the settings.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="ValidationException">One of them is missing or out of its range.</exception>
    public static ServiceSettings Read(IConfiguration configuration)
        => new(
            Read<TlsOptions>(configuration, TlsOptions.SectionName),
            Read<ImageOptions>(configuration, ImageOptions.SectionName),
            Read<ConversionOptions>(configuration, ConversionOptions.SectionName),
            Read<RecognitionOptions>(configuration, RecognitionOptions.SectionName),
            Read<WorkbookOptions>(configuration, WorkbookOptions.SectionName),
            Read<LogOptions>(configuration, LogOptions.SectionName));

    /// <summary>
    /// Reads a section and holds it to its annotations.
    /// </summary>
    /// <typeparam name="TOptions">The type of the settings.</typeparam>
    /// <param name="configuration">The configuration.</param>
    /// <param name="section">The name of the section.</param>
    /// <returns>The values.</returns>
    private static TOptions Read<TOptions>(IConfiguration configuration, string section)
        where TOptions : class, new()
    {
        TOptions options;
        try
        {
            options = configuration.GetSection(section).Get<TOptions>() ?? new TOptions();
        }
        catch (InvalidOperationException exception)
        {
            throw new ValidationException($"The section {section} cannot be read.", exception);
        }

        Validator.ValidateObject(options, new ValidationContext(options), validateAllProperties: true);
        return options;
    }
}
