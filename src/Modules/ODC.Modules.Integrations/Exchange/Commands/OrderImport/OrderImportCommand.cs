using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Exchange.Commands.OrderImport;

/// <summary>
/// Gives a file to be imported: it is checked in the background and nothing is saved before its owner confirms it.
/// </summary>
/// <param name="Kind">What is imported.</param>
/// <param name="File">The file.</param>
/// <param name="Options">The choices made beside it.</param>
/// <param name="RequestKey">The key of the request: a repeated one orders nothing new.</param>
[NoPermission("The desk asks for the permission of the kind and for the fresh confirmation it needs.")]
public sealed record OrderImportCommand(string Kind, FileUpload File, IReadOnlyDictionary<string, string> Options, Guid? RequestKey) : ICommand<Result<JobDto>>;
