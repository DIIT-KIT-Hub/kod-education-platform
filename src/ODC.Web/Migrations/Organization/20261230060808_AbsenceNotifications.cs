using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261230060808_AbsenceNotifications : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled', 'DocumentToAcquaint', 'AcquaintanceOverdue', 'ResolutionAssigned', 'ResolutionReported', 'ResolutionReturned', 'ResolutionDone', 'ResolutionDueSoon', 'ResolutionOverdue', 'ResolutionOverdueForAuthor', 'ResolutionDueMoved', 'DocumentToSeal', 'ContractExpiring', 'ContractNoticeDeadline', 'ContractExpired', 'AbsenceRecorded', 'SubstituteAppointed', 'AppealAssigned', 'AppealDueSoon', 'AppealOverdue', 'AppealToReturn', 'AppealFirstReview', 'AppealExtensionNotice', 'DocumentAnnulled', 'ExportReady', 'ExportFailed', 'ImportReady', 'ImportFinished', 'ImportFailed')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled', 'DocumentToAcquaint', 'AcquaintanceOverdue', 'ResolutionAssigned', 'ResolutionReported', 'ResolutionReturned', 'ResolutionDone', 'ResolutionDueSoon', 'ResolutionOverdue', 'ResolutionOverdueForAuthor', 'ResolutionDueMoved', 'DocumentToSeal', 'ContractExpiring', 'ContractNoticeDeadline', 'ContractExpired', 'AppealAssigned', 'AppealDueSoon', 'AppealOverdue', 'AppealToReturn', 'AppealFirstReview', 'AppealExtensionNotice', 'DocumentAnnulled', 'ExportReady', 'ExportFailed', 'ImportReady', 'ImportFinished', 'ImportFailed')");
    }
}
