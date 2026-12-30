using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;

/// <summary>
/// Changes a saved route: its name, people, signature and who uses it. Documents made with it stay as they are.
/// </summary>
/// <param name="Id">The saved route.</param>
/// <param name="Name">The name.</param>
/// <param name="IsShared">Whether every author of the organization uses it.</param>
/// <param name="Signature">The signature every signer makes (nothing chosen: each document takes the one of its file).</param>
/// <param name="Stages">The stages in order.</param>
/// <param name="ForTypeId">The type of documents a shared route is written for, if any: the conditions of its stages may ask of its fields.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record UpdateSavedRouteCommand(
    Guid Id,
    string Name,
    bool IsShared,
    SignatureChoiceDto Signature,
    IReadOnlyList<RouteStage> Stages,
    Guid? ForTypeId = null,
    string? Revision = null) : ICommand<Result>;
