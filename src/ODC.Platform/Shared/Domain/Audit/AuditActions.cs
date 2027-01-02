namespace ODC.Platform.Shared.Domain.Audit;

/// <summary>
/// Codes of audited actions.
/// </summary>
public static class AuditActions
{
    /// <summary>Successful sign-in.</summary>
    public const string SignIn = "auth.sign-in";

    /// <summary>Failed sign-in attempt.</summary>
    public const string SignInFailed = "auth.sign-in-failed";

    /// <summary>Account locked out after failed attempts.</summary>
    public const string LockedOut = "auth.locked-out";

    /// <summary>Sign-out.</summary>
    public const string SignOut = "auth.sign-out";

    /// <summary>Authenticator app enrolled.</summary>
    public const string AuthenticatorEnrolled = "auth.authenticator-enrolled";

    /// <summary>Authenticator reset.</summary>
    public const string AuthenticatorReset = "auth.authenticator-reset";

    /// <summary>
    /// The code that lets a new authenticator be connected after a reset, e-mailed to the account's address (audit AUTH-02).
    /// </summary>
    public const string AuthenticatorCodeSent = "auth.authenticator-code-sent";

    /// <summary>The owner moved the second factor to a new authenticator app in the profile.</summary>
    public const string AuthenticatorReplaced = "auth.authenticator-replaced";

    /// <summary>A sensitive action opened by a fresh confirmation with the second factor (audit AUTH-01).</summary>
    public const string StepUpConfirmed = "auth.step-up";

    /// <summary>A passkey added by the owner.</summary>
    public const string PasskeyAdded = "auth.passkey-added";

    /// <summary>A passkey removed by the owner.</summary>
    public const string PasskeyRemoved = "auth.passkey-removed";

    /// <summary>Recovery codes regenerated.</summary>
    public const string RecoveryCodesGenerated = "auth.recovery-codes";

    /// <summary>A recovery code used up instead of the authenticator.</summary>
    public const string RecoveryCodeUsed = "auth.recovery-code-used";

    /// <summary>Password changed by the user.</summary>
    public const string PasswordChanged = "auth.password-changed";

    /// <summary>Password reset by an administrator.</summary>
    public const string PasswordReset = "auth.password-reset";

    /// <summary>A one-time activation code sent to the owner of an account that waits for activation.</summary>
    public const string ActivationCodeSent = "auth.activation-code-sent";

    /// <summary>A wrong activation code entered for an account that waits for activation.</summary>
    public const string ActivationFailed = "auth.activation-failed";

    /// <summary>Too many wrong activation codes: the account gets no codes until it is invited again.</summary>
    public const string ActivationLocked = "auth.activation-locked";

    /// <summary>The owner proved the e-mail and chose the first password.</summary>
    public const string AccountActivated = "auth.account-activated";

    /// <summary>
    /// A code that confirms the account's changed address e-mailed to it (review R1-X01); the details name the address.
    /// </summary>
    public const string EmailConfirmationSent = "auth.email-confirmation-sent";

    /// <summary>
    /// The owner proved the account's changed address with the code e-mailed to it (review R1-X01); the details name the
    /// address.
    /// </summary>
    public const string EmailConfirmed = "auth.email-confirmed";

    /// <summary>Session revoked.</summary>
    public const string SessionRevoked = "auth.session-revoked";

    /// <summary>
    /// A just-rotated refresh token accepted from another browser or network than the one it was rotated for, or a renewal of
    /// a bound sign-in with a proof its device's key did not make (nothing was renewed).
    /// </summary>
    public const string SessionAnomaly = "auth.session-anomaly";

    /// <summary>A sign-in bound to the key of its browser's device (W3C Device Bound Session Credentials).</summary>
    public const string SessionBound = "auth.session-bound";

    /// <summary>The generated signing key of the tokens could not be read, and the server made a new one.</summary>
    public const string SigningKeyReplaced = "auth.signing-key-replaced";

    /// <summary>An account linked with a provider that signs its owner in instead of the password.</summary>
    public const string SsoLinked = "auth.sso-linked";

    /// <summary>An account detached from a provider by its owner or an administrator.</summary>
    public const string SsoUnlinked = "auth.sso-unlinked";

    /// <summary>A sign-in provider set up.</summary>
    public const string SsoProviderCreated = "auth.sso-provider-created";

    /// <summary>A sign-in provider changed.</summary>
    public const string SsoProviderUpdated = "auth.sso-provider-updated";

    /// <summary>A sign-in provider deleted with the links of the accounts to it.</summary>
    public const string SsoProviderDeleted = "auth.sso-provider-deleted";

    /// <summary>An account linked with a person of a directory whose password signs them in.</summary>
    public const string LdapLinked = "auth.ldap-linked";

    /// <summary>A directory set up as a sign-in provider.</summary>
    public const string LdapProviderCreated = "auth.ldap-provider-created";

    /// <summary>A directory's settings changed.</summary>
    public const string LdapProviderUpdated = "auth.ldap-provider-updated";

    /// <summary>A directory deleted with the links of the accounts to it.</summary>
    public const string LdapProviderDeleted = "auth.ldap-provider-deleted";

    /// <summary>The connection to a directory checked by an administrator; the entity's identifier is empty for one not saved yet.</summary>
    public const string LdapProviderChecked = "auth.ldap-provider-checked";

    /// <summary>User created.</summary>
    public const string UserCreated = "users.created";

    /// <summary>User updated.</summary>
    public const string UserUpdated = "users.updated";

    /// <summary>
    /// Addresses typed for new or changed accounts were refused, because accounts outside the administrator's organizations
    /// hold them (audit finding TEN-05): who, in which organization, how many; never the addresses. The platform's trail.
    /// </summary>
    public const string UserAddressesRefused = "users.addresses-refused";

    /// <summary>
    /// The operator made an account a platform administrator (<c>grant-administrator EMAIL --yes</c>, audit findings TEN-03
    /// and TEN-04). The platform's trail.
    /// </summary>
    public const string AdministratorGranted = "users.administrator-granted";

    /// <summary>
    /// The operator erased the personal data of an account nobody uses any more (<c>anonymize-account EMAIL --yes</c>,
    /// audit finding DB-13). The platform's trail and those of the active organizations that had a copy of the profile.
    /// </summary>
    public const string AccountAnonymized = "users.anonymized";

    /// <summary>User blocked or unblocked.</summary>
    public const string UserStatusChanged = "users.status-changed";

    /// <summary>Users imported.</summary>
    public const string UsersImported = "users.imported";

    /// <summary>Users exported.</summary>
    public const string UsersExported = "users.exported";

    /// <summary>Role created or changed.</summary>
    public const string RoleChanged = "roles.changed";

    /// <summary>Role deleted.</summary>
    public const string RoleDeleted = "roles.deleted";

    /// <summary>Organization unit created or changed.</summary>
    public const string UnitChanged = "structure.changed";

    /// <summary>Code of an organization in the state register (ЄДРПОУ) entered, changed or removed.</summary>
    public const string OrganizationCodeChanged = "organizations.code-changed";

    /// <summary>Organization suspended by the platform.</summary>
    public const string OrganizationSuspended = "organizations.suspended";

    /// <summary>Suspended organization opened again.</summary>
    public const string OrganizationResumed = "organizations.resumed";

    /// <summary>Organization deleted with its database, files and key.</summary>
    public const string OrganizationDeleted = "organizations.deleted";

    /// <summary>A platform administrator decided to delete an organization after the days of grace.</summary>
    public const string OrganizationDeletionScheduled = "organizations.deletion-scheduled";

    /// <summary>A decided deletion of an organization taken back before anything was deleted.</summary>
    public const string OrganizationDeletionCancelled = "organizations.deletion-cancelled";

    /// <summary>New passwords of an organization's database roles.</summary>
    public const string OrganizationPasswordsRotated = "organizations.passwords-rotated";

    /// <summary>The creation of an organization failed in the background; what it had created was removed.</summary>
    public const string OrganizationCreationFailed = "organizations.creation-failed";

    /// <summary>The database and files of an organization replaced with a backup (in its trail and in the platform's).</summary>
    public const string OrganizationRestored = "organizations.restored";

    /// <summary>The master database and the platform's files restored from a backup on a server that lost them.</summary>
    public const string PlatformRestored = "platform.restored";

    /// <summary>A backup of an organization made (by the schedule, on request or by the operator's command).</summary>
    public const string OrganizationBackupMade = "organizations.backup-made";

    /// <summary>A backup of an organization that was not made, or does not read.</summary>
    public const string OrganizationBackupFailed = "organizations.backup-failed";

    /// <summary>A platform administrator asked for a backup of an organization.</summary>
    public const string OrganizationBackupRequested = "organizations.backup-requested";

    /// <summary>A backup of the platform made.</summary>
    public const string PlatformBackupMade = "platform.backup-made";

    /// <summary>A backup of the platform that was not made, or does not read.</summary>
    public const string PlatformBackupFailed = "platform.backup-failed";

    /// <summary>A platform administrator asked for a backup of the platform.</summary>
    public const string PlatformBackupRequested = "platform.backup-requested";

    /// <summary>The audit trail of an organization exported before its database was deleted.</summary>
    public const string OrganizationTrailExported = "organizations.trail-exported";

    /// <summary>
    /// An earlier archive of the trail of an organization being deleted could not be read with its key (truncated,
    /// damaged), so it could not be given to the platform: it was moved aside unchanged (the details name the new file
    /// and the error) and the deletion went on (reviews R4-V05, R5-V05). It stays encrypted with the organization's key,
    /// which goes with the deletion: the cabinet cannot read it any more.
    /// </summary>
    public const string OrganizationArchiveDamaged = "organizations.archive-damaged";

    /// <summary>Unit type created or changed.</summary>
    public const string UnitTypeChanged = "structure.type-changed";

    /// <summary>Unit type deleted.</summary>
    public const string UnitTypeDeleted = "structure.type-deleted";

    /// <summary>Document created.</summary>
    public const string DocumentCreated = "documents.created";

    /// <summary>Document changed (details, route or file) by its author.</summary>
    public const string DocumentUpdated = "documents.updated";

    /// <summary>Document submitted for signing.</summary>
    public const string DocumentSubmitted = "documents.submitted";

    /// <summary>Document withdrawn from signing.</summary>
    public const string DocumentWithdrawn = "documents.withdrawn";

    /// <summary>Document signed.</summary>
    public const string DocumentSigned = "documents.signed";

    /// <summary>Signing declined.</summary>
    public const string DocumentRejected = "documents.rejected";

    /// <summary>Electronic seal of the organization put on a document.</summary>
    public const string DocumentSealed = "documents.sealed";

    /// <summary>Document returned by whoever keeps the seal: they declined to put it.</summary>
    public const string DocumentSealDeclined = "documents.seal-declined";

    /// <summary>Journal of the uses of the seal exported to a file.</summary>
    public const string SealUsesExported = "documents.seal-uses-exported";

    /// <summary>Document approved without a signature.</summary>
    public const string DocumentApproved = "documents.approved";

    /// <summary>Approval of a document declined.</summary>
    public const string DocumentApprovalDeclined = "documents.approval-declined";

    /// <summary>Document acknowledged as read.</summary>
    public const string DocumentAcknowledged = "documents.acknowledged";

    /// <summary>Document archived.</summary>
    public const string DocumentArchived = "documents.archived";

    /// <summary>Document taken back from the archive.</summary>
    public const string DocumentRestored = "documents.restored";

    /// <summary>Document deleted.</summary>
    public const string DocumentDeleted = "documents.deleted";

    /// <summary>Parties of a completed document asked to annul it.</summary>
    public const string DocumentAnnulmentStarted = "documents.annulment-started";

    /// <summary>Annulment of a document refused by a party or withdrawn; it stays in force.</summary>
    public const string DocumentAnnulmentDeclined = "documents.annulment-declined";

    /// <summary>Document annulled by agreement of its parties.</summary>
    public const string DocumentAnnulled = "documents.annulled";

    /// <summary>Signing route saved under a name.</summary>
    public const string SavedRouteCreated = "documents.route-created";

    /// <summary>Saved signing route changed, shared or taken back.</summary>
    public const string SavedRouteUpdated = "documents.route-updated";

    /// <summary>Saved signing route deleted.</summary>
    public const string SavedRouteDeleted = "documents.route-deleted";

    /// <summary>Deadline of a document's stage moved.</summary>
    public const string DocumentDeadlineMoved = "documents.deadline-moved";

    /// <summary>Participant a document waited for replaced by another person.</summary>
    public const string DocumentReassigned = "documents.reassigned";

    /// <summary>Absence of a person recorded with their substitute.</summary>
    public const string AbsenceRecorded = "documents.absence-recorded";

    /// <summary>Absence of a person ended early or called off.</summary>
    public const string AbsenceEnded = "documents.absence-ended";

    /// <summary>Group of signers added.</summary>
    public const string SignerGroupCreated = "documents.signer-group-created";

    /// <summary>Group of signers changed.</summary>
    public const string SignerGroupUpdated = "documents.signer-group-updated";

    /// <summary>Group of signers deleted.</summary>
    public const string SignerGroupDeleted = "documents.signer-group-deleted";

    /// <summary>Type of documents added.</summary>
    public const string DocumentTypeCreated = "documents.type-created";

    /// <summary>Type of documents changed.</summary>
    public const string DocumentTypeUpdated = "documents.type-updated";

    /// <summary>Type of documents deleted.</summary>
    public const string DocumentTypeDeleted = "documents.type-deleted";

    /// <summary>Ready-made pack of document types installed.</summary>
    public const string DocumentPackInstalled = "documents.pack-installed";

    /// <summary>Template of documents added.</summary>
    public const string DocumentTemplateCreated = "documents.template-created";

    /// <summary>Template of documents changed.</summary>
    public const string DocumentTemplateUpdated = "documents.template-updated";

    /// <summary>Template of documents deleted.</summary>
    public const string DocumentTemplateDeleted = "documents.template-deleted";

    /// <summary>Letterhead added.</summary>
    public const string LetterheadCreated = "documents.letterhead-created";

    /// <summary>Letterhead changed.</summary>
    public const string LetterheadUpdated = "documents.letterhead-updated";

    /// <summary>Letterhead deleted.</summary>
    public const string LetterheadDeleted = "documents.letterhead-deleted";

    /// <summary>File of a document made from its template or text.</summary>
    public const string DocumentComposed = "documents.composed";

    /// <summary>A document signed outside the cabinet was brought in.</summary>
    public const string DocumentImported = "documents.imported";

    /// <summary>Files signed outside the cabinet were refused.</summary>
    public const string DocumentImportRefused = "documents.import-refused";

    /// <summary>The signatures of an imported document were checked again.</summary>
    public const string DocumentImportRechecked = "documents.import-rechecked";

    /// <summary>Registration journal added.</summary>
    public const string RegistrationJournalCreated = "registration.journal-created";

    /// <summary>Registration journal changed.</summary>
    public const string RegistrationJournalUpdated = "registration.journal-updated";

    /// <summary>Registration journal deleted.</summary>
    public const string RegistrationJournalDeleted = "registration.journal-deleted";

    /// <summary>Book of a registration journal exported.</summary>
    public const string RegistrationBookExported = "registration.book-exported";

    /// <summary>Document registered in a journal.</summary>
    public const string DocumentRegistered = "documents.registered";

    /// <summary>What a journal says of a document corrected.</summary>
    public const string DocumentRegistrationChanged = "documents.registration-changed";

    /// <summary>Case added to the nomenclature.</summary>
    public const string CaseFileCreated = "casefiles.created";

    /// <summary>Case of the nomenclature changed.</summary>
    public const string CaseFileUpdated = "casefiles.updated";

    /// <summary>Nomenclature copied to the next year.</summary>
    public const string CaseFilesRolledOver = "casefiles.rolled-over";

    /// <summary>Case closed.</summary>
    public const string CaseFileClosed = "casefiles.closed";

    /// <summary>Document filed into a case or moved to another one.</summary>
    public const string CaseFileDocumentFiled = "casefiles.document-filed";

    /// <summary>Archive package of a case downloaded.</summary>
    public const string CaseFileArchiveDownloaded = "casefiles.archive-downloaded";

    /// <summary>Case handed over to the archive.</summary>
    public const string CaseFileTransferred = "casefiles.transferred";

    /// <summary>Destruction of a case or a document forbidden.</summary>
    public const string LegalHoldPlaced = "casefiles.hold-placed";

    /// <summary>Prohibition to destroy a case or a document lifted.</summary>
    public const string LegalHoldLifted = "casefiles.hold-lifted";

    /// <summary>Act of destruction prepared.</summary>
    public const string DestructionActPrepared = "casefiles.act-prepared";

    /// <summary>Act of destruction approved by one of its two approvers.</summary>
    public const string DestructionActApproved = "casefiles.act-approved";

    /// <summary>Act of destruction refused.</summary>
    public const string DestructionActRefused = "casefiles.act-refused";

    /// <summary>Act of destruction cancelled.</summary>
    public const string DestructionActCancelled = "casefiles.act-cancelled";

    /// <summary>Execution of an act of destruction begun.</summary>
    public const string DestructionStarted = "casefiles.destruction-started";

    /// <summary>Documents of a case destroyed by an act.</summary>
    public const string CaseFileDestroyed = "casefiles.destroyed";

    /// <summary>Act of destruction carried out whole.</summary>
    public const string DestructionActExecuted = "casefiles.act-executed";

    /// <summary>Files of a closed case stamped: its evidence record begun.</summary>
    public const string CaseEvidenceStamped = "casefiles.evidence-stamped";

    /// <summary>Evidence record of a case renewed.</summary>
    public const string CaseEvidenceRenewed = "casefiles.evidence-renewed";

    /// <summary>Case not stamped, or its evidence record not renewed.</summary>
    public const string CaseEvidenceFailed = "casefiles.evidence-failed";

    /// <summary>Evidence record of a case verified by a person.</summary>
    public const string CaseEvidenceVerified = "casefiles.evidence-verified";

    /// <summary>Long-term copy of a signed document made.</summary>
    public const string LongTermCopyCreated = "casefiles.copy-created";

    /// <summary>Long-term copy of a signed document renewed with another time-stamp.</summary>
    public const string LongTermCopyRenewed = "casefiles.copy-renewed";

    /// <summary>Long-term copy of a signed document not made or not renewed.</summary>
    public const string LongTermCopyFailed = "casefiles.copy-failed";

    /// <summary>Certificate of the newest time-stamp of a long-term copy ended before its renewal.</summary>
    public const string LongTermCopyLapsed = "casefiles.copy-lapsed";

    /// <summary>Stored long-term copy lost or changed.</summary>
    public const string LongTermCopyDamaged = "casefiles.copy-damaged";

    /// <summary>Stored file of a document lost or changed.</summary>
    public const string DocumentIntegrityFailed = "documents.integrity-failed";

    /// <summary>Failed check of a stored file acknowledged.</summary>
    public const string DocumentIntegrityAcknowledged = "documents.integrity-acknowledged";

    /// <summary>Document linked to another one.</summary>
    public const string DocumentLinked = "documents.linked";

    /// <summary>Link between documents removed.</summary>
    public const string DocumentUnlinked = "documents.unlinked";

    /// <summary>Counterparty added to the directory.</summary>
    public const string CounterpartyCreated = "counterparties.created";

    /// <summary>Counterparty changed.</summary>
    public const string CounterpartyUpdated = "counterparties.updated";

    /// <summary>Counterparty offered to authors no more.</summary>
    public const string CounterpartyDeactivated = "counterparties.deactivated";

    /// <summary>Counterparty offered to authors again.</summary>
    public const string CounterpartyActivated = "counterparties.activated";

    /// <summary>Counterparty deleted.</summary>
    public const string CounterpartyDeleted = "counterparties.deleted";

    /// <summary>Counterparties imported from a file.</summary>
    public const string CounterpartiesImported = "counterparties.imported";

    /// <summary>Directory of counterparties exported to a file.</summary>
    public const string CounterpartiesExported = "counterparties.exported";

    /// <summary>Annex added to a document.</summary>
    public const string DocumentAnnexAdded = "documents.annex-added";

    /// <summary>Annex of a document changed.</summary>
    public const string DocumentAnnexChanged = "documents.annex-changed";

    /// <summary>Annex taken off a document.</summary>
    public const string DocumentAnnexRemoved = "documents.annex-removed";

    /// <summary>Annexes of a document put in another order.</summary>
    public const string DocumentAnnexesReordered = "documents.annexes-reordered";

    /// <summary>Document register exported to a file.</summary>
    public const string DocumentsExported = "documents.exported";

    /// <summary>Round of acquaintance with a document begun.</summary>
    public const string AcquaintanceStarted = "acquaintance.started";

    /// <summary>People added to a round of acquaintance.</summary>
    public const string AcquaintanceRecipientsAdded = "acquaintance.recipients-added";

    /// <summary>People of a round of acquaintance reminded by whoever keeps it.</summary>
    public const string AcquaintanceReminded = "acquaintance.reminded";

    /// <summary>Round of acquaintance closed.</summary>
    public const string AcquaintanceClosed = "acquaintance.closed";

    /// <summary>Sheet of a round of acquaintance, or a signature of it, saved to a file.</summary>
    public const string AcquaintanceExported = "acquaintance.exported";

    /// <summary>Document acknowledged by a person of a round of acquaintance.</summary>
    public const string DocumentAcquainted = "documents.acquainted";

    /// <summary>Resolution written on a document.</summary>
    public const string ResolutionCreated = "resolutions.created";

    /// <summary>Part of a resolution handed on by its responsible person.</summary>
    public const string ResolutionDelegated = "resolutions.delegated";

    /// <summary>Report about a resolution given.</summary>
    public const string ResolutionReported = "resolutions.reported";

    /// <summary>Report about a resolution accepted.</summary>
    public const string ResolutionAccepted = "resolutions.accepted";

    /// <summary>Report about a resolution returned.</summary>
    public const string ResolutionReturned = "resolutions.returned";

    /// <summary>Resolution called off.</summary>
    public const string ResolutionCancelled = "resolutions.cancelled";

    /// <summary>Last day of a resolution moved.</summary>
    public const string ResolutionDueMoved = "resolutions.due-moved";

    /// <summary>Resolution taken under control or off it.</summary>
    public const string ResolutionControlChanged = "resolutions.control-changed";

    /// <summary>People of a resolution changed.</summary>
    public const string ResolutionAssigneesChanged = "resolutions.assignees-changed";

    /// <summary>Resolution that waits for its author's signature written or changed; its people are told of nothing.</summary>
    public const string ResolutionDrafted = "resolutions.drafted";

    /// <summary>Resolution signed by its author.</summary>
    public const string ResolutionSigned = "documents.resolution-signed";

    /// <summary>Signature of a resolution saved to a file.</summary>
    public const string ResolutionSignatureDownloaded = "resolutions.signature-downloaded";

    /// <summary>List of resolutions exported to a file.</summary>
    public const string ResolutionsExported = "resolutions.exported";

    /// <summary>Terms of a contract filled in.</summary>
    public const string ContractTermsSet = "contracts.terms-set";

    /// <summary>Terms of a contract changed, by a person or by its automatic prolongation.</summary>
    public const string ContractTermsChanged = "contracts.terms-changed";

    /// <summary>Note on the disagreements of a contract changed.</summary>
    public const string ContractDisagreementNoteChanged = "contracts.disagreement-note-changed";

    /// <summary>Contract ended early.</summary>
    public const string ContractTerminated = "contracts.terminated";

    /// <summary>Contract carried out.</summary>
    public const string ContractCompleted = "contracts.completed";

    /// <summary>Register of contracts exported to a file.</summary>
    public const string ContractsExported = "contracts.exported";

    /// <summary>Citizen's appeal registered.</summary>
    public const string AppealRegistered = "appeals.registered";

    /// <summary>Citizen's appeal given to a unit or a person.</summary>
    public const string AppealAssigned = "appeals.assigned";

    /// <summary>Deadline of a citizen's appeal extended.</summary>
    public const string AppealExtended = "appeals.extended";

    /// <summary>Deadline of a citizen's appeal shortened.</summary>
    public const string AppealShortened = "appeals.shortened";

    /// <summary>Citizen's appeal marked to be returned to its applicant, or the mark taken off.</summary>
    public const string AppealReturnPlanned = "appeals.return-planned";

    /// <summary>Citizen's appeal returned to its applicant.</summary>
    public const string AppealReturned = "appeals.returned";

    /// <summary>Citizen's appeal left without consideration.</summary>
    public const string AppealSetAside = "appeals.set-aside";

    /// <summary>Citizen's appeal sent on to another body.</summary>
    public const string AppealRedirected = "appeals.redirected";

    /// <summary>Document that answers a citizen's appeal chosen.</summary>
    public const string AppealAnswerLinked = "appeals.answer-linked";

    /// <summary>Document that answers a citizen's appeal taken off.</summary>
    public const string AppealAnswerUnlinked = "appeals.answer-unlinked";

    /// <summary>Answer to a citizen's appeal signed.</summary>
    public const string AppealAnswered = "appeals.answered";

    /// <summary>Citizen's appeal closed.</summary>
    public const string AppealClosed = "appeals.closed";

    /// <summary>Citizen's appeal taken back to work.</summary>
    public const string AppealReopened = "appeals.reopened";

    /// <summary>Received document added to a citizen's appeal.</summary>
    public const string AppealFileLinked = "appeals.file-linked";

    /// <summary>Received document taken off a citizen's appeal.</summary>
    public const string AppealFileUnlinked = "appeals.file-unlinked";

    /// <summary>Personal data of the applicant of a citizen's appeal erased.</summary>
    public const string AppealApplicantErased = "appeals.applicant-erased";

    /// <summary>Report about citizens' appeals exported to a file.</summary>
    public const string AppealReportExported = "appeals.report-exported";

    /// <summary>Topic of citizens' appeals added.</summary>
    public const string AppealTopicCreated = "appeals.topic-created";

    /// <summary>Topic of citizens' appeals changed.</summary>
    public const string AppealTopicUpdated = "appeals.topic-updated";

    /// <summary>Deal room created.</summary>
    public const string DealRoomCreated = "deals.room-created";

    /// <summary>Deal room, or what a person does in it, changed.</summary>
    public const string DealRoomUpdated = "deals.room-updated";

    /// <summary>Deal room closed.</summary>
    public const string DealRoomClosed = "deals.room-closed";

    /// <summary>Deal room opened again.</summary>
    public const string DealRoomReopened = "deals.room-reopened";

    /// <summary>Deal room put into the archive.</summary>
    public const string DealRoomArchived = "deals.room-archived";

    /// <summary>People let into a deal room (the details give their number).</summary>
    public const string DealRoomMemberAdded = "deals.member-added";

    /// <summary>Person taken out of a deal room, or left it.</summary>
    public const string DealRoomMemberRemoved = "deals.member-removed";

    /// <summary>Document added to a deal room.</summary>
    public const string DealRoomDocumentAdded = "deals.document-added";

    /// <summary>Document taken out of a deal room.</summary>
    public const string DealRoomDocumentRemoved = "deals.document-removed";

    /// <summary>File offered in a deal room (its name is not told).</summary>
    public const string DealRoomOfferMade = "deals.offer-made";

    /// <summary>Offered file became a document of the organization.</summary>
    public const string DealRoomOfferAccepted = "deals.offer-accepted";

    /// <summary>Offered file declined.</summary>
    public const string DealRoomOfferDeclined = "deals.offer-declined";

    /// <summary>Nobody decided on an offered file in time, and it was deleted.</summary>
    public const string DealRoomOfferExpired = "deals.offer-expired";

    /// <summary>Timeline of a deal room written to a file.</summary>
    public const string DealRoomTimelineExported = "deals.timeline-exported";

    /// <summary>Topic of citizens' appeals deleted.</summary>
    public const string AppealTopicDeleted = "appeals.topic-deleted";

    /// <summary>Day nobody works added.</summary>
    public const string NonWorkingDayCreated = "appeals.non-working-day-created";

    /// <summary>Day nobody works changed.</summary>
    public const string NonWorkingDayUpdated = "appeals.non-working-day-updated";

    /// <summary>Day nobody works deleted.</summary>
    public const string NonWorkingDayDeleted = "appeals.non-working-day-deleted";

    /// <summary>Texts of the documents asked to be indexed anew.</summary>
    public const string DocumentsReindexRequested = "documents.reindex-requested";

    /// <summary>File of a document or a signature opened or downloaded.</summary>
    public const string DocumentDownloaded = "documents.downloaded";

    /// <summary>Comment to a document added.</summary>
    public const string DocumentCommentAdded = "documents.comment-added";

    /// <summary>Comment to a document changed by its author.</summary>
    public const string DocumentCommentEdited = "documents.comment-edited";

    /// <summary>Comment to a document deleted.</summary>
    public const string DocumentCommentDeleted = "documents.comment-deleted";

    /// <summary>Public verification code of a document created.</summary>
    public const string DocumentVerificationCodeCreated = "documents.verification-code-created";

    /// <summary>Public verification code of a document revoked.</summary>
    public const string DocumentVerificationCodeRevoked = "documents.verification-code-revoked";

    /// <summary>Person without an account invited to sign a document.</summary>
    public const string ExternalInvited = "documents.external-invited";

    /// <summary>New code sent to a person without an account.</summary>
    public const string ExternalInvitationResent = "documents.external-resent";

    /// <summary>Invitation of a person without an account ended before a decision.</summary>
    public const string ExternalInvitationRevoked = "documents.external-revoked";

    /// <summary>Invitation of a person without an account ran out of time.</summary>
    public const string ExternalInvitationExpired = "documents.external-expired";

    /// <summary>Person without an account proved with their key who they are.</summary>
    public const string ExternalIdentified = "documents.external-identified";

    /// <summary>Key of another person shown with the code of an invitation.</summary>
    public const string ExternalIdentificationFailed = "documents.external-identification-failed";

    /// <summary>Invitation locked for a while after several keys of other people.</summary>
    public const string ExternalLocked = "documents.external-locked";

    /// <summary>Document first opened by a person without an account.</summary>
    public const string ExternalOpened = "documents.external-opened";

    /// <summary>Document signed by a person without an account.</summary>
    public const string ExternalSigned = "documents.external-signed";

    /// <summary>Signing refused by a person without an account.</summary>
    public const string ExternalRefused = "documents.external-refused";

    /// <summary>News article created, changed or published.</summary>
    public const string NewsChanged = "news.changed";

    /// <summary>News article deleted.</summary>
    public const string NewsDeleted = "news.deleted";

    /// <summary>A moderator deleted someone else's comment on a news article.</summary>
    public const string NewsCommentDeleted = "news.comment-deleted";

    /// <summary>A user uploaded a new profile photo.</summary>
    public const string ProfilePhotoChanged = "users.photo-changed";

    /// <summary>
    /// Data changed by a command that names no action of its own (the record of the entry lists what changed; the
    /// details name the command).
    /// </summary>
    public const string DataChanged = "data.changed";

    /// <summary>Files signed with the file signing tool and kept for the signer (the details count the files and name the parameters and the server's check, never the files: their names are personal).</summary>
    public const string FilesSigned = "signing.files-signed";

    /// <summary>The signer deleted a file signed with the file signing tool.</summary>
    public const string SignedFileDeleted = "signing.signed-file-deleted";

    /// <summary>A file signed with the file signing tool was deleted because its signer left the organization and its time came.</summary>
    public const string SignedFileExpired = "signing.signed-file-expired";

    /// <summary>The operator approved a downloaded trust list that brought new CA certificates (the details name them).</summary>
    public const string TrustListApproved = "signing.trust-list-approved";

    /// <summary>
    /// The owner bound their taxpayer number (РНОКПП) to their account by signing the cabinet's challenge with their key
    /// (the platform's trail; the details name the certificate's issuer and serial number, never the number).
    /// </summary>
    public const string TaxNumberConfirmed = "signing.tax-number-confirmed";

    /// <summary>
    /// The owner of a key proved a taxpayer number another account had already confirmed (review R2-Q01: a stooge
    /// account, or the owner's second one), so the binding was refused (the platform's trail; the details name the other
    /// account and the certificate's issuer and serial number, never the number).
    /// </summary>
    public const string TaxNumberTaken = "signing.tax-number-taken";

    /// <summary>
    /// A platform administrator read the evidence of a confirmed taxpayer number — the signed statements, or one
    /// signature file (review R2-V03; the platform's trail, the entity is the account).
    /// </summary>
    public const string TaxNumberEvidenceRead = "signing.tax-number-evidence-read";

    /// <summary>
    /// The operator archived the entries of a trail older than a moment (operator command <c>audit-archive</c>): the
    /// entity is the moment (ISO 8601) — the only rows the trail lets the same transaction delete —, the details name
    /// the encrypted archive, its number of entries and the SHA-256 of its content.
    /// </summary>
    public const string AuditArchived = "audit.archived";

    /// <summary>
    /// The key of the audit chains was created (the platform's trail; the details say whether chains of an earlier key
    /// remain, which then fail their verification until the operator accepts them).
    /// </summary>
    public const string AuditChainKeyCreated = "audit.chain-key-created";

    /// <summary>
    /// A verification found a trail's chain broken — an entry changed, removed, inserted past the chain or moved, a
    /// checkpoint forged or gone, the chain shortened (the entity is the trail, <c>AuditTrail</c>; the details describe
    /// the breaks). Written in the organization's trail and the platform's, logged as critical; <c>/health/ready</c> is
    /// degraded until a verification finds the trail whole again or the operator accepts it.
    /// </summary>
    public const string AuditChainBroken = "audit.chain-broken";

    /// <summary>
    /// A verification found a trail's chain whole: the operator's (<c>audit-verify</c>) or the server's after a break.
    /// </summary>
    public const string AuditChainVerified = "audit.chain-verified";

    /// <summary>
    /// The operator accepted a trail as it is after a break (<c>audit-verify accept</c>): its entries outside the chain
    /// were taken in and the verification starts at a new checkpoint.
    /// </summary>
    public const string AuditChainAccepted = "audit.chain-accepted";

    /// <summary>
    /// Somebody read the audit log (PCI DSS 10.2.1.3: every access to the audit trail is itself audited): written to the
    /// platform's trail at every read of a page, the details naming the trail, the filters (never the searched text) and
    /// the page.
    /// </summary>
    public const string AuditViewed = "audit.viewed";

    /// <summary>
    /// The operator brought a dead outbox message back (operator command <c>outbox retry</c>): its attempts start again
    /// and it is due at once. The entity is the message; the details name its event, its failed attempts and when it
    /// died, never its payload.
    /// </summary>
    public const string OutboxRetried = "outbox.retried";

    /// <summary>
    /// The operator discarded a dead outbox message (operator command <c>outbox discard … --yes</c>): its reactions will
    /// never run. The entity is the message; the details name its event, its failed attempts and its last error.
    /// </summary>
    public const string OutboxDiscarded = "outbox.discarded";

    /// <summary>
    /// The operator brought a dead e-mail back (operator command <c>email retry</c>, review R4-W02): its attempts start
    /// again and it is due at once. The platform's trail; the entity is the message; the details name the recipient's
    /// domain, its failed attempts, its last error and when it died, never the address or the content.
    /// </summary>
    public const string EmailRetried = "email.retried";

    /// <summary>
    /// The operator discarded a dead e-mail (operator command <c>email discard … --yes</c>): it is never sent. The
    /// platform's trail; the entity is the message; the details name the recipient's domain and its last error.
    /// </summary>
    public const string EmailDiscarded = "email.discarded";

    /// <summary>
    /// The operator made every waiting e-mail due again (operator command <c>email resume</c>, review R4-X05): the cause
    /// that put them off — the mail server, its settings — is repaired. One entry per command in the platform's trail; the
    /// details count the e-mails and name the latest attempt planned before, never an address.
    /// </summary>
    public const string EmailResumed = "email.resumed";

    /// <summary>
    /// The platform created the key of its files (requests to the support, images, the trails of deleted organizations):
    /// the master database held none and nothing encrypted with an earlier one was found (review R5-V07). The platform's
    /// trail, written with the key in one save.
    /// </summary>
    public const string PlatformKeyCreated = "storage.platform-key-created";

    /// <summary>
    /// The operator declared the key of the platform's files lost (<c>platform-key lost --yes</c>, review R5-Y01): the files
    /// and archives it encrypted were moved aside and the rows that name them forgotten (profile photos, images, the
    /// attachments of requests). The platform's trail, written with the forgetting in one save; the new key follows as
    /// <see cref="PlatformKeyCreated"/>.
    /// </summary>
    public const string PlatformKeyLost = "storage.platform-key-lost";

    /// <summary>
    /// The files of an organization or of the platform got a new key (operator command <c>rotate-file-key</c>, audit
    /// finding DB-12); the previous one stays until every file is encrypted again. The platform's trail, written with the
    /// key in one save.
    /// </summary>
    public const string FileKeyAdded = "storage.file-key-added";

    /// <summary>
    /// The previous key of an organization's or the platform's files was removed: every file reads with the current one.
    /// The platform's trail, written with the removal in one save.
    /// </summary>
    public const string FileKeyRetired = "storage.file-key-retired";

    /// <summary>
    /// The malware scanner found malware in an upload, so it was refused and nothing was stored. The trail of the place it
    /// was sent to; the details name the kind, the size, the SHA-256 and the malware, never the file's name.
    /// </summary>
    public const string MalwareRefused = "storage.malware-refused";

    /// <summary>
    /// An upload was let through although the malware scanner did not scan it (<c>Storage:Antivirus:WhenUnavailable</c> is
    /// <c>Accept</c>). The trail of the place it was sent to.
    /// </summary>
    public const string UploadNotScanned = "storage.upload-not-scanned";

    /// <summary>
    /// A person changed how they are told of notifications outside the cabinet (the profile, «Сповіщення»). The platform's
    /// trail: the settings belong to the account.
    /// </summary>
    public const string NotificationSettingsChanged = "notifications.settings-changed";

    /// <summary>
    /// E-mails about notifications were stopped by the link or the mail program's button of such an e-mail, without a sign-in:
    /// the entry names the account the link belongs to and no author, since nobody proved who they are. The platform's trail.
    /// </summary>
    public const string NotificationsUnsubscribed = "notifications.unsubscribed";

    /// <summary>The key the cabinet proves itself to the push services with was created (the platform's trail).</summary>
    public const string PushKeyCreated = "notifications.push-key-created";

    /// <summary>
    /// A person turned the notifications on in a browser (the platform's trail; the details name the browser, never its
    /// address or keys).
    /// </summary>
    public const string PushSubscribed = "notifications.push-subscribed";

    /// <summary>
    /// The notifications of a browser were turned off: by the person, by another account that turned them on there, or by the
    /// cabinet, when the push service does not know the browser any more (the platform's trail).
    /// </summary>
    public const string PushUnsubscribed = "notifications.push-unsubscribed";

    /// <summary>A person linked a Telegram chat to their account by a one-time code (the platform's trail).</summary>
    public const string TelegramLinked = "notifications.telegram-linked";

    /// <summary>
    /// The Telegram chat of an account was disconnected: in the profile, by the bot's command or because the person blocked
    /// the bot (the platform's trail).
    /// </summary>
    public const string TelegramUnlinked = "notifications.telegram-unlinked";

    /// <summary>
    /// A person created an API key of their own (the platform's trail, like the account; the details name the key, its
    /// first characters, the organization, the scopes and the end, never the secret).
    /// </summary>
    public const string ApiKeyCreated = "integrations.api-key-created";

    /// <summary>An API key was revoked by its owner or by an administrator of the organization (the platform's trail).</summary>
    public const string ApiKeyRevoked = "integrations.api-key-revoked";

    /// <summary>
    /// An API key ended by itself (the platform's trail): its time ran out, or the security of its owner's account changed
    /// (a new password, a reset, a block, ended sessions).
    /// </summary>
    public const string ApiKeyExpired = "integrations.api-key-expired";

    /// <summary>
    /// A program read the cabinet through MCP with an API key (the organization's trail; the entity is the key, the details name
    /// the tool, never its arguments): at most one entry a minute per key and tool.
    /// </summary>
    public const string McpCalled = "integrations.mcp-called";

    /// <summary>A webhook of the organization was created; the details name it, its server and its events.</summary>
    public const string WebhookCreated = "integrations.webhook-created";

    /// <summary>A webhook of the organization was changed.</summary>
    public const string WebhookUpdated = "integrations.webhook-updated";

    /// <summary>A webhook of the organization was deleted with its deliveries.</summary>
    public const string WebhookDeleted = "integrations.webhook-deleted";

    /// <summary>A webhook got a new signing secret (never named).</summary>
    public const string WebhookSecretRotated = "integrations.webhook-secret-rotated";

    /// <summary>A delivery of a webhook was put into the queue again by a person.</summary>
    public const string WebhookRedelivered = "integrations.webhook-redelivered";

    /// <summary>A test delivery of a webhook was asked for.</summary>
    public const string WebhookTested = "integrations.webhook-tested";

    /// <summary>
    /// The cabinet switched a webhook off by itself: too many failures in a row, or the server answered that the address is
    /// gone (410).
    /// </summary>
    public const string WebhookDisabled = "integrations.webhook-disabled";

    /// <summary>
    /// A connection of the organization's identity system (SCIM) was created; the details name it, its unit, its role and its
    /// end, never the token.
    /// </summary>
    public const string ScimConnectionCreated = "integrations.scim-connection-created";

    /// <summary>A SCIM connection got a new token (never named); the former one ended.</summary>
    public const string ScimConnectionRenewed = "integrations.scim-connection-renewed";

    /// <summary>A SCIM connection was revoked: its token works no more, the accounts it created stay.</summary>
    public const string ScimConnectionRevoked = "integrations.scim-connection-revoked";

    /// <summary>
    /// A SCIM connection created an account, or took over one a connection of the organization had created. Like every action
    /// of a connection it is in the organization's trail, by the system; the user agent names the connection.
    /// </summary>
    public const string ScimUserCreated = "integrations.scim-user-created";

    /// <summary>A SCIM connection changed an account.</summary>
    public const string ScimUserUpdated = "integrations.scim-user-updated";

    /// <summary>A SCIM connection blocked an account; its sign-ins ended.</summary>
    public const string ScimUserBlocked = "integrations.scim-user-blocked";

    /// <summary>A SCIM connection unblocked an account.</summary>
    public const string ScimUserUnblocked = "integrations.scim-user-unblocked";

    /// <summary>A SCIM connection let an account go: blocked, without the position the connection gave.</summary>
    public const string ScimUserRemoved = "integrations.scim-user-removed";

    /// <summary>
    /// A maintenance of the cabinet was planned (ADR 0011): by a platform administrator or by the operator's command
    /// <c>maintenance on</c>. The platform's trail; the entity is the window; the details name its mode and its planned
    /// start and end in Kyiv time.
    /// </summary>
    public const string MaintenanceScheduled = "maintenance.scheduled";

    /// <summary>A planned or running maintenance was changed: its time, its mode, how it ends or its message.</summary>
    public const string MaintenanceChanged = "maintenance.changed";

    /// <summary>
    /// A maintenance began: the cabinet is read-only or closed. Written once per window — with the change that begins it
    /// at once, else by the background work when the planned start has come (by the system).
    /// </summary>
    public const string MaintenanceStarted = "maintenance.started";

    /// <summary>
    /// A maintenance that had begun ended: by a platform administrator, by the operator (<c>maintenance off</c>) or, for
    /// a window that ends as planned, by the clock (by the system).
    /// </summary>
    public const string MaintenanceEnded = "maintenance.ended";

    /// <summary>A planned maintenance was called off before it began.</summary>
    public const string MaintenanceCancelled = "maintenance.cancelled";

    /// <summary>
    /// A platform administrator began to work in the cabinet during a maintenance (the bypass of their sign-in), after a
    /// fresh confirmation with the second factor.
    /// </summary>
    public const string MaintenanceBypassStarted = "maintenance.bypass-started";

    /// <summary>A platform administrator ended the bypass of their sign-in.</summary>
    public const string MaintenanceBypassEnded = "maintenance.bypass-ended";

    /// <summary>A person ordered an export too large to wait for; a worker prepares it.</summary>
    public const string JobExportOrdered = "exchange.export-ordered";

    /// <summary>A person gave a file for an import; a worker checks it, and nothing is saved before they confirm.</summary>
    public const string JobImportOrdered = "exchange.import-ordered";

    /// <summary>A person confirmed a checked import; a worker saves it.</summary>
    public const string JobImportConfirmed = "exchange.import-confirmed";

    /// <summary>A person gave up an export or an import, or deleted its prepared file.</summary>
    public const string JobCancelled = "exchange.job-cancelled";

    /// <summary>The file of an ordered export was prepared, with the rights its owner had at that moment.</summary>
    public const string JobFilePrepared = "exchange.file-prepared";

    /// <summary>A person downloaded a prepared file.</summary>
    public const string JobFileDownloaded = "exchange.file-downloaded";
}
