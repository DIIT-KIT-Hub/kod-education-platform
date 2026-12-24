using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationCode;

/// <summary>
/// Reads the code for whoever sees the document.
/// </summary>
/// <param name="desk">The rules of the codes.</param>
internal sealed class GetVerificationCodeHandler(VerificationCodeDesk desk) : IRequestHandler<GetVerificationCodeQuery, Result<DocumentVerificationCodeDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentVerificationCodeDto>> HandleAsync(GetVerificationCodeQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.FindDocumentAsync(request.DocumentId, cancellationToken) is not { } document)
        {
            return DocumentService.NotFound();
        }

        var code = await desk.FindInForceAsync(document.Id, cancellationToken);
        return await desk.DescribeAsync(document, code, cancellationToken);
    }
}
