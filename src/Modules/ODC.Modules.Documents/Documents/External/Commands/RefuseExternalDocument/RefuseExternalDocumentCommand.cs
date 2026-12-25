using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.External.Commands.RefuseExternalDocument;

/// <summary>
/// Refuses to sign, as a member would: the document goes back to its author.
/// </summary>
/// <param name="Reason">Why.</param>
[NoPermission("the invited person, once their key proved who they are; the handler checks it")]
public sealed record RefuseExternalDocumentCommand(string Reason) : ICommand<Result>;
