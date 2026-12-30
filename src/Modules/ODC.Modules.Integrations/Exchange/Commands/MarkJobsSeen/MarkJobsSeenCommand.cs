using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Exchange.Commands.MarkJobsSeen;

/// <summary>
/// Marks how one's own jobs ended as seen: the page showed it.
/// </summary>
/// <param name="Ids">The jobs.</param>
[NoPermission("One's own jobs; any other one is passed over.")]
public sealed record MarkJobsSeenCommand(IReadOnlyList<Guid> Ids) : ICommand<Result>;
