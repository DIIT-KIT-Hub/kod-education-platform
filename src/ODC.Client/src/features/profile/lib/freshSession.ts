import type { ActiveSessionDto } from "@/shared/api/schema";

/**
 * Tells until when this browser, new to the account, may not end the sessions of earlier devices.
 * @param sessions The person's active sessions, or undefined while they are not known.
 * @returns The moment, or null when it may end every other one.
 */
export function protectedUntil(sessions: readonly ActiveSessionDto[] | undefined): string | null {
    if (!sessions?.some((session) => !session.isCurrent && !session.canEnd)) {
        return null;
    }

    return sessions.find((session) => session.isCurrent)?.freshUntil ?? null;
}
