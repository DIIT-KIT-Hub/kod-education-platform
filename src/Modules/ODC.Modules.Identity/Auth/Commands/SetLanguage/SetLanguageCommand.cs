using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Commands.SetLanguage;

/// <summary>
/// The request.
/// </summary>
/// <param name="Language">A supported language code (<see cref="Languages"/>).</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record SetLanguageCommand(string Language) : ICommand<Result>;
