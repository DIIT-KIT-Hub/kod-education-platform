using System.Net.Mime;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// A document of an imported file.
/// </summary>
/// <param name="File">The file.</param>
/// <param name="ContentType">The type it is served as.</param>
/// <param name="IsContainer">Whether it is the received file itself (a signed PDF).</param>
internal sealed record ImportContent(InspectedFile File, string ContentType, bool IsContainer)
{
    /// <summary>
    /// Gets a value indicating whether the cabinet knows the type; any other is only downloaded.
    /// </summary>
    public bool IsKnown => ContentType != MediaTypeNames.Application.Octet;
}
