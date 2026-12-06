using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Signing.Commands.RecordFilesSigned;

/// <summary>
/// What the file signing tool reports after signing files in the browser: names and parameters only, never the content
/// and never the certificate (the server cannot check what the browser says about it, so the journal does not record it).
/// </summary>
/// <param name="FileNames">The names of the signed files.</param>
/// <param name="Format">The signature format.</param>
/// <param name="Level">The signature level: <c>B-B</c>, <c>B-T</c>, <c>B-LT</c> or <c>B-LTA</c>.</param>
[RequirePermission(Permissions.Signing.Use)]
public sealed record RecordFilesSignedCommand(
    IReadOnlyList<string> FileNames,
    SignatureFormat Format,
    string? Level) : ICommand<Result>;
