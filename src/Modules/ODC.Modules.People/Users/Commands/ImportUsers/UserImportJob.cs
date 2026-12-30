using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Commands.ImportUsers;

/// <summary>
/// The import of people (kind <c>people.users</c>): the loading service gives the file, the command does the rest.
/// </summary>
/// <param name="handler">The handler of the command, with its permission and step-up.</param>
internal sealed class UserImportJob(IRequestHandler<ImportUsersCommand, Result<UserImportReportDto>> handler) : IImportJob
{
    /// <summary>
    /// The kind of the import.
    /// </summary>
    public const string Kind = "people.users";

    /// <inheritdoc />
    public string Permission => Permissions.Users.Import;

    /// <inheritdoc />
    public bool RequiresStepUp => true;

    /// <inheritdoc />
    public long MaxSize => ImportUsersHandler.MaxImportSize;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Extensions { get; } = [".xlsx", ".csv"];

    /// <inheritdoc />
    public async Task<Result<ImportOutcome>> RunAsync(ImportInput input, bool apply, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        var file = new FileUpload(input.Content, input.FileName, "application/octet-stream", input.Length);
        var result = await handler.HandleAsync(new ImportUsersCommand(file, DryRun: !apply), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        var report = result.Value;
        return new ImportOutcome(
            report.TotalRows,
            report.UsersToCreate,
            report.UsersToUpdate,
            report.UsersUnchanged,
            report.Applied,
            [.. report.Errors.Select(static e => new ImportProblem(e.Row, e.Email, e.Message))]);
    }
}
