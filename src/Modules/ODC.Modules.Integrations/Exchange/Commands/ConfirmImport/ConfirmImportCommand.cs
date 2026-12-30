using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Exchange.Commands.ConfirmImport;

/// <summary>
/// Confirms one of the person's own checked imports.
/// </summary>
/// <param name="Id">The job.</param>
[NoPermission("One's own jobs; the kind's permission and the fresh confirmation are asked by the desk.")]
public sealed record ConfirmImportCommand(Guid Id) : ICommand<Result<JobDto>>;
