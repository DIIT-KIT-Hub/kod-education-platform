namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The byte range of a PDF signature, <c>/ByteRange [0 FirstLength SecondOffset SecondLength]</c>: the signature value
/// (<c>/Contents &lt;…&gt;</c>) lies exactly between <see cref="FirstLength"/> and <see cref="SecondOffset"/>.
/// </summary>
/// <param name="FirstLength">The length of the first range (from the start of the file).</param>
/// <param name="SecondOffset">The start of the second range.</param>
/// <param name="SecondLength">The length of the second range.</param>
internal readonly record struct PdfByteRange(int FirstLength, int SecondOffset, int SecondLength)
{
    /// <summary>
    /// Gets where the signed bytes end.
    /// </summary>
    public int End => SecondOffset + SecondLength;
}
