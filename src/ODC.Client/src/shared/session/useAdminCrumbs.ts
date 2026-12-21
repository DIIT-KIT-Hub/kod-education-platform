import { useLingui } from "@lingui/react/macro";
import { adminSectionsOf } from "./adminSections";
import { useCurrentUser } from "./session";
import type { Breadcrumb } from "@/shared/ui/PageHeader";

/**
 * The first step of the breadcrumbs of every administration page: the hub. Whoever has a single section gets none: the hub
 * would only lead them back to it.
 * @returns The step, or nothing.
 */
export function useAdminCrumbs(): readonly Breadcrumb[] {
    const { t } = useLingui();
    return adminSectionsOf(useCurrentUser()).length === 1 ? [] : [{ text: t`Адміністрування`, to: "/admin" }];
}
