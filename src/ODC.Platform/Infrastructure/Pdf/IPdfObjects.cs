namespace ODC.Platform.Infrastructure.Pdf;

/// <summary>
/// Takes the objects of a PDF file: kept until the file is written (<see cref="PdfObjectWriter"/>) or written at once
/// (<see cref="PdfFileWriter"/>).
/// </summary>
public interface IPdfObjects
{
    /// <summary>
    /// Adds an object.
    /// </summary>
    /// <param name="value">Its value.</param>
    /// <returns>Its number.</returns>
    int Add(string value);

    /// <summary>
    /// Takes a number for an object that is written later.
    /// </summary>
    /// <returns>The number.</returns>
    int Reserve();

    /// <summary>
    /// Writes a reserved object.
    /// </summary>
    /// <param name="number">The number taken for it.</param>
    /// <param name="value">The value.</param>
    void Set(int number, string value);

    /// <summary>
    /// Adds a compressed stream.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="entries">More entries of its dictionary.</param>
    /// <returns>The number of the object.</returns>
    int AddStream(ReadOnlySpan<byte> content, string entries = "");
}
