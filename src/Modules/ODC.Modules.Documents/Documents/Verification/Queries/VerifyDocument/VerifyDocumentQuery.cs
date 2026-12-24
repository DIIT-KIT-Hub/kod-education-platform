using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;

/// <summary>
/// Tells whoever holds a printed copy what the cabinet knows of the document its code belongs to.
/// </summary>
/// <param name="Code">The end of the public address.</param>
[NoPermission("anybody holding a copy with the code: the code of 160 random bits is what opens the few facts of the public page")]
public sealed record VerifyDocumentQuery(string Code) : IQuery<Result<VerifiedDocumentDto>>;
