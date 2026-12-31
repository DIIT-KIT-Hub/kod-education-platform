using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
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
            // Another change of the rights is being saved: the confirmed import waits for its turn, it has not failed (review R12-F05).
            return string.Equals(result.Error.Code, PlatformAdministrators.BusyCode, StringComparison.Ordinal)
                ? new Error(result.Error.Code, result.Error.Message, ErrorType.Unavailable)
                : result.Error;
        }

        var report = result.Value;
        return new ImportOutcome(
            report.TotalRows,
            report.UsersToCreate,
            report.UsersToUpdate,
            report.UsersUnchanged,
            report.Applied,
            [.. report.Errors.Select(static e => new ImportProblem(e.Row, e.Email, e.Message))],
            report.Applied ? Notes(report) : null);
    }

    /// <summary>
    /// Whom the import wrote to, and whom the administrator has to tell of the activation themselves (review R12-F10).
    /// </summary>
    /// <param name="report">The report of the applied import.</param>
    /// <returns>The sentences.</returns>
    private static List<string> Notes(UserImportReportDto report)
    {
        var notes = new List<string>();
        if (report.UsersToCreate > 0)
        {
            notes.Add(report.EmailConfigured
                ? Texts.T("Запрошень активувати обліковий запис надіслано: {0} із {1}.", report.InvitationsSent, report.UsersToCreate)
                : Texts.T("Кабінет не надсилає листів, тому повідомте новим працівникам самі, як активувати обліковий запис."));
        }

        if (report.ActivationCalls > 0)
        {
            notes.Add(report.EmailConfigured
                ? Texts.T("Розблоковано людей, які ще не активували обліковий запис: {0}. Їм надіслано листи про активацію.", report.ActivationCalls)
                : Texts.T("Розблоковано людей, які ще не активували обліковий запис: {0}. Повідомте їм про активацію самі: кабінет не надсилає листів.", report.ActivationCalls));
        }

        return notes;
    }
}
