using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Exchange.Commands.RemoveJob;

/// <summary>
/// Gives up one of the person's own unfinished jobs, or deletes the files of a finished one.
/// </summary>
/// <param name="Id">The job.</param>
[NoPermission("One's own jobs; giving one up changes nothing else.")]
public sealed record RemoveJobCommand(Guid Id) : ICommand<Result>;
