using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.External.Domain;

namespace ODC.Modules.Documents.Documents.External.Commands.EnterInvitationCode;

/// <summary>
/// The body of <c>POST /api/v1/external-signing/code</c>: the code travels in it, never in an address.
/// </summary>
/// <param name="Code">The code as it was typed or pasted.</param>
public sealed record EnterInvitationCodeRequestDto([Display(Name = "Код запрошення")][Required][MaxLength(InvitationCode.MaxLength)] string Code);
