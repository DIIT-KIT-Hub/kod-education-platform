namespace ODC.Processing.Core.Protocol;

/// <summary>
/// The addresses of the processing service.
/// </summary>
public static class ProcessingRoutes
{
    /// <summary>
    /// Encodes an image: the body is the upload with its declared length, the answer the renditions (<see cref="RenditionFrame"/>).
    /// </summary>
    public const string Images = "/v1/images";

    /// <summary>
    /// Makes a PDF: the body is a .docx file with its declared length, the answer the PDF.
    /// </summary>
    public const string DocxToPdf = "/v1/conversions/docx-to-pdf";

    /// <summary>
    /// Reads the words of a scan: the body is a PDF or an image with its declared length, the answer the text (<see cref="RecognitionFrame"/>).
    /// </summary>
    public const string Recognitions = "/v1/recognitions";

    /// <summary>
    /// Reads an uploaded table: the body is a workbook or a CSV file with its declared length, the answer its rows (<see cref="TableFrame"/>).
    /// </summary>
    public const string Workbooks = "/v1/workbooks";

    /// <summary>
    /// Says that the service answers.
    /// </summary>
    public const string Health = "/health/live";
}
