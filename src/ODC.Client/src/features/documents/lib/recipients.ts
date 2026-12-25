import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { Briefcase, Building2, User, Users, type LucideIcon } from "lucide-react";
import type { AcquaintanceEntryState, AcquaintanceRecipientDto, AcquaintanceSourceKind, RecipientOptionDto } from "@/shared/api/schema";

/** The most units, positions, groups and people one round names (the server's rule). */
export const maxRecipientChoices = 300;

/** What a recipient is, under its name. */
export const recipientKindNames: Record<AcquaintanceSourceKind, MessageDescriptor> = {
    Unit: msg`Підрозділ`,
    Position: msg`Посада`,
    Group: msg`Група`,
    Person: msg`Працівник`,
};

/** The pictures of the recipients. */
export const recipientIcons: Record<AcquaintanceSourceKind, LucideIcon> = {
    Unit: Building2,
    Position: Briefcase,
    Group: Users,
    Person: User,
};

/**
 * A chosen recipient.
 */
export interface ChosenRecipient {
    /** What was found. */
    readonly option: RecipientOptionDto;
    /** Of a unit: whether the people of the units under it are asked too. */
    readonly withSubUnits: boolean;
}

/**
 * The identity of a recipient: a position is a role in a unit.
 * @param option The recipient.
 * @returns The key.
 */
export function recipientKey(option: RecipientOptionDto): string {
    return [option.kind, option.id, option.roleId ?? ""].join("/");
}

/**
 * The choice as the server takes it.
 * @param chosen The chosen recipients.
 * @returns The body.
 */
export function recipientsBody(chosen: readonly ChosenRecipient[]): AcquaintanceRecipientDto[] {
    return chosen.map(({ option, withSubUnits }) => ({
        kind: option.kind,
        id: option.id,
        roleId: option.roleId,
        withSubUnits: option.kind === "Unit" && withSubUnits,
    }));
}

/**
 * Reads the state of a filter.
 * @param value The value.
 * @returns The state, or undefined for any other value.
 */
export function stateOf(value: string | null): AcquaintanceEntryState | undefined {
    return value === "Pending" || value === "Acknowledged" ? value : undefined;
}
