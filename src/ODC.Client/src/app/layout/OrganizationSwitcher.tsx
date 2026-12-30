import { useLingui } from "@lingui/react/macro";
import { ArrowRight, Building2 } from "lucide-react";
import { openInOrganization } from "@/shared/api/organization";
import type { OrganizationAccess } from "@/shared/api/schema";
import { hasPermission, Permissions, useAuthContext, useCurrentUser } from "@/shared/session/session";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Select } from "@/shared/ui/Select";
import styles from "./OrganizationSwitcher.module.css";

/**
 * The bar of the organization the cabinet works in, one line at the top of every page: its full name, a quiet line of text
 * (the short name and the code are in its tooltip: there is nothing to press) — or, for a person of several organizations,
 * the switch that opens another one (the cabinet loads again at that organization's address) —, why the user is there (a guest, the platform's administrator) and, for
 * a platform administrator, the registry of all of them.
 * @returns The bar, or nothing without an organization.
 */
export function OrganizationSwitcher() {
    const { t } = useLingui();
    const { organization, organizations } = useAuthContext();
    const platform = hasPermission(useCurrentUser(), Permissions.administrationAll);
    if (!organization) {
        return null;
    }

    const accessNames: Record<OrganizationAccess, string> = {
        Member: "",
        Guest: t`Гість`,
        Platform: t`Адміністратор усіх організацій`,
        System: "",
        Anonymous: "",
    };
    const label = (code: string, name: string, shortName: string | null, access: OrganizationAccess) =>
        [shortName ? `${shortName} — ${name}` : name, accessNames[access], code].filter(Boolean).join(" · ");

    return (
        <section className={styles.bar} data-screen-only="" aria-label={t`Поточна організація`}>
            <Icon icon={Building2} size="sm" className={styles.icon} />
            {organizations.length > 1 ? (
                <div className={styles.switch}>
                    <Select
                        fit
                        aria-label={t`Перейти до іншої організації`}
                        value={organization.code}
                        options={organizations.map((o) => ({ value: o.code, label: label(o.code, o.name, o.shortName, o.access) }))}
                        onChange={(code) => {
                            if (code !== organization.code) {
                                openInOrganization(code, "/");
                            }
                        }}
                    />
                </div>
            ) : (
                <span className={styles.name} title={label(organization.code, organization.name, organization.shortName, "Member")}>
                    {organization.name}
                </span>
            )}
            {(accessNames[organization.access] || platform) && (
                <div className={styles.actions}>
                    {accessNames[organization.access] && <Badge tone="inverse">{accessNames[organization.access]}</Badge>}
                    {platform && (
                        <ButtonLink to="/admin/organizations" variant="secondary" iconEnd={ArrowRight}>
                            {t`Усі організації`}
                        </ButtonLink>
                    )}
                </div>
            )}
        </section>
    );
}
