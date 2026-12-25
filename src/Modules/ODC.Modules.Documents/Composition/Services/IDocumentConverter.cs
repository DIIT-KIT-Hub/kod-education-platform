using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// Makes a PDF of a .docx file the server filled in itself; never of a file somebody uploaded.
/// </summary>
internal interface IDocumentConverter
{
    /// <summary>
    /// Gets a value indicating whether the server can make a PDF.
    /// </summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Makes a PDF.
    /// </summary>
    /// <param name="docx">The filled file.</param>
    /// <param name="cancellationToken">Stops the program.</param>
    /// <returns>The PDF, or the failure (503 <c>conversion_failed</c>).</returns>
    Task<Result<byte[]>> ToPdfAsync(byte[] docx, CancellationToken cancellationToken);
}
