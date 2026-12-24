using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;
using QRCoder;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationQrCode;

/// <summary>
/// Draws the QR code on the server (no external service sees the address).
/// </summary>
/// <param name="desk">The rules of the codes.</param>
internal sealed class GetVerificationQrCodeHandler(VerificationCodeDesk desk) : IRequestHandler<GetVerificationQrCodeQuery, Result<byte[]>>
{
    /// <summary>
    /// The pixels of a module: sharp on paper at 3–4 cm.
    /// </summary>
    private const int PixelsPerModule = 10;

    /// <inheritdoc />
    public async Task<Result<byte[]>> HandleAsync(GetVerificationQrCodeQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.FindDocumentAsync(request.DocumentId, cancellationToken) is not { } document)
        {
            return DocumentService.NotFound();
        }

        var code = await desk.FindInForceAsync(document.Id, cancellationToken);
        var address = code is null ? null : desk.FindAddress(code);
        return address is null ? Error.NotFound(Texts.T("Документ не має коду перевірки.")) : Draw(address);
    }

    /// <summary>
    /// Draws an address (error correction M: a fold or a stamp over the corner does no harm).
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The PNG image.</returns>
    private static byte[] Draw(string address)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(address, QRCodeGenerator.ECCLevel.M);
        using var image = new PngByteQRCode(data);
        return image.GetGraphic(PixelsPerModule);
    }
}
