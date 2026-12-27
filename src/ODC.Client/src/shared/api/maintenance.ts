import type { MaintenanceStatusDto } from "./schema";

/**
 * What a refusal of the maintenance tells of the cabinet's state (the member `maintenance` of its problem).
 */
export type MaintenanceNotice = Pick<MaintenanceStatusDto, "now" | "phase" | "window">;

/**
 * An answer the server refused because the cabinet is under maintenance.
 */
export interface MaintenanceRefusal {
    /** Whether the whole cabinet is closed; else only changes are refused. */
    readonly closed: boolean;
    /** The state; undefined when the proxy answered for a server that is stopped. */
    readonly notice: MaintenanceNotice | undefined;
    /** When the server wants to be asked again, in milliseconds. */
    readonly retryAfter: number | undefined;
}

/** The code of whatever is refused while the cabinet is closed. */
export const closedCode = "maintenance";

/** The code of a change refused while the cabinet only shows what it holds. */
export const readOnlyCode = "maintenance_read_only";

/**
 * Listeners told of every such refusal.
 */
const listeners = new Set<(refusal: MaintenanceRefusal) => void>();

/**
 * Subscribes to the refusals of the maintenance: a page learns of it from whichever answer comes first.
 * @param listener Called with each refusal.
 * @returns The unsubscribe function.
 */
export function onMaintenanceRefusal(listener: (refusal: MaintenanceRefusal) => void): () => void {
    listeners.add(listener);
    return () => listeners.delete(listener);
}

/**
 * Tells the listeners of a refusal.
 * @param refusal The refusal.
 */
export function reportMaintenanceRefusal(refusal: MaintenanceRefusal): void {
    listeners.forEach((listener) => listener(refusal));
}

/**
 * Tells whether a code is one of the maintenance's.
 * @param code The code of a problem.
 * @returns True for both codes.
 */
export function isMaintenanceCode(code: string): boolean {
    return code === closedCode || code === readOnlyCode;
}

/**
 * Reads the state a refusal carries.
 * @param value The `maintenance` member of the problem.
 * @returns The state, or undefined when there is none.
 */
export function noticeOf(value: unknown): MaintenanceNotice | undefined {
    const isNotice =
        typeof value === "object" &&
        value !== null &&
        "now" in value &&
        typeof value.now === "string" &&
        "phase" in value &&
        "window" in value;
    return isNotice ? (value as MaintenanceNotice) : undefined;
}
