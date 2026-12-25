import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/**
 * The author's actions with the invitations of people without an account.
 */
export const externalInvitationsApi = {
    /**
     * Sends a letter with a new code; the former one stops working.
     * @param id The document.
     * @param invitationId The invitation.
     * @returns Settles once the letter is queued.
     */
    resend: (id: string, invitationId: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/external-invitations/{invitationId}/letters", { params: { path: { id, invitationId } } })),
    /**
     * Ends an invitation: its code opens nothing any more.
     * @param id The document.
     * @param invitationId The invitation.
     * @returns Settles once it is ended.
     */
    revoke: (id: string, invitationId: string) =>
        unwrap(api.DELETE("/api/v1/documents/{id}/external-invitations/{invitationId}", { params: { path: { id, invitationId } } })),
};
