import type { DocumentDetailsDto } from "@/shared/api/schema";

/**
 * Whether a completed document was only approved: nobody signed it, so its parties approve the act of annulment too.
 * @param document The document.
 * @returns Whether its parties approve instead of signing.
 */
export function isApprovedOnly(document: DocumentDetailsDto): boolean {
    return !document.stages.some((stage) => stage.participants.some((participant) => participant.role === "Sign"));
}
