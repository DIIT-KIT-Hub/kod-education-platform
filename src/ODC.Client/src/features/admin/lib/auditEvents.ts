import type { MessageDescriptor } from "@lingui/core";
import type { AuditEntryDto } from "@/shared/api/schema";
import { auditEntityNames } from "@/shared/i18n/auditNames";
import { auditActionNames } from "@/shared/i18n/display";

/**
 * The word that stands for the platform's own trail where an organization's code names that organization's.
 */
export const platformTrail = "platform";

/**
 * Translates a message (the `t` of `useLingui`).
 */
type Translate = (descriptor: MessageDescriptor) => string;

/**
 * The name of an event: its translation, or the code of an action this version does not know.
 * @param entry The entry.
 * @param t Translates.
 * @returns The name.
 */
export function auditEventName(entry: Pick<AuditEntryDto, "action">, t: Translate): string {
    const name = Object.hasOwn(auditActionNames, entry.action) ? auditActionNames[entry.action] : undefined;
    return name ? t(name) : entry.action;
}

/**
 * The name of a kind of data an action changed: its translation, or the server's word for one this version does not know.
 * @param entity The kind of data.
 * @param t Translates.
 * @returns The name.
 */
export function auditEntityName(entity: string, t: Translate): string {
    const name = Object.hasOwn(auditEntityNames, entity) ? auditEntityNames[entity] : undefined;
    return name ? t(name) : entity;
}

/**
 * The line under the name of an event: its details, or — for a change nobody gave a name of its own — the kinds of things
 * it changed (its details name a command of the server, which tells the reader nothing).
 * @param entry The entry.
 * @param t Translates.
 * @returns The line, if there is anything to say.
 */
export function auditSummary(entry: AuditEntryDto, t: Translate): string | null {
    if (entry.action !== "data.changed") {
        return entry.details;
    }

    const kinds = entry.changes.filter((change) => change.state !== "Truncated").map((change) => auditEntityName(change.entity, t));
    return [...new Set(kinds)].join(", ");
}

/**
 * The address of the page of one event.
 * @param entry The entry.
 * @returns The address.
 */
export function auditEventPath(entry: Pick<AuditEntryDto, "id" | "organizationCode">): string {
    return `/admin/audit/${encodeURIComponent(entry.organizationCode ?? platformTrail)}/${entry.id}`;
}
