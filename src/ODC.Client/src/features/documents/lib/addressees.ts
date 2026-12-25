import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { Briefcase, Users, type LucideIcon } from "lucide-react";
import type { RouteSourceKind } from "@/shared/api/schema";

/** What a step may be addressed to instead of a person. */
export type AddresseeKind = Exclude<RouteSourceKind, "Person">;

/** Who acts for a position and for a group, under its name. */
export const addresseeKindNames: Record<AddresseeKind, MessageDescriptor> = {
    Position: msg`Посада: діє будь-хто, хто її обіймає`,
    Group: msg`Група: діє будь-хто з неї`,
};

/** The pictures of a position and of a group. */
export const addresseeIcons: Record<AddresseeKind, LucideIcon> = {
    Position: Briefcase,
    Group: Users,
};

/**
 * Whether a place of a route is a position or a group.
 * @param kind What stands in the place; undefined for a person.
 * @returns True unless it is a person.
 */
export function isAddressee(kind: RouteSourceKind | undefined): kind is AddresseeKind {
    return kind !== undefined && kind !== "Person";
}
