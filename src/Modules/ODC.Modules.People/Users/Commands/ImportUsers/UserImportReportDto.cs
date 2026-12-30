namespace ODC.Modules.People.Users.Commands.ImportUsers;

/// <summary>
/// The outcome of a user import (or of its dry run).
/// </summary>
/// <param name="TotalRows">The number of data rows.</param>
/// <param name="UsersToCreate">The number of accounts that are (or would be) created.</param>
/// <param name="UsersToUpdate">The number of accounts that are (or would be) updated.</param>
/// <param name="UsersUnchanged">The number of accounts that already are as the file has them. An account whose data the importer may
/// not see is never counted here, so the numbers tell nothing of it.</param>
/// <param name="Applied">Whether the changes were saved.</param>
/// <param name="Errors">The validation problems; the import is applied only when there are none.</param>
/// <param name="InvitationsSent">How many of the new accounts were e-mailed an invitation: zero while the cabinet sends no e-mail.</param>
/// <param name="ActivationCalls">How many accounts the import unblocked while they awaited activation: their
/// owners are called to it by e-mail when the cabinet sends e-mail, and the administrator tells them otherwise. They are no new
/// accounts and are not counted among the invitations.</param>
/// <param name="EmailConfigured">Whether the cabinet sends e-mail: when it does not, nobody was written to, whatever the import
/// created or unblocked.</param>
public sealed record UserImportReportDto(
    int TotalRows,
    int UsersToCreate,
    int UsersToUpdate,
    int UsersUnchanged,
    bool Applied,
    IReadOnlyList<ImportRowErrorDto> Errors,
    int InvitationsSent,
    int ActivationCalls,
    bool EmailConfigured);
