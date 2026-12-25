import { api } from "@/shared/api/client";
import { unwrap } from "@/shared/api/problem";

/**
 * The annulment of a completed document by agreement of its parties.
 */
export const annulmentApi = {
    /**
     * Has the cabinet draw up the act of annulment and send it to the parties.
     * @param id The document.
     * @param reason Why the document should no longer be in force.
     * @returns The act.
     */
    start: (id: string, reason: string) =>
        unwrap(api.POST("/api/v1/documents/{id}/annulment", { params: { path: { id } }, body: { reason } })),
};
