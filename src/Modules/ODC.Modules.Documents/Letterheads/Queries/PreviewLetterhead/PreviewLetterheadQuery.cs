using ODC.Modules.Documents.Letterheads.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Letterheads.Queries.PreviewLetterhead;

/// <summary>
/// A sample document on a letterhead that need not be saved. Nothing is kept.
/// </summary>
/// <param name="Content">What the letterhead prints.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record PreviewLetterheadQuery(LetterheadContent Content) : IQuery<Result<byte[]>>;
