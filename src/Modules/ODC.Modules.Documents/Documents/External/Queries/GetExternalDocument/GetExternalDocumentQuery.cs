using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalDocument;

/// <summary>
/// Reads the document an invited person was asked to sign.
/// </summary>
[NoPermission("the invited person, once their key proved who they are; the handler checks it")]
public sealed record GetExternalDocumentQuery : IQuery<Result<ExternalDocumentDto>>;
