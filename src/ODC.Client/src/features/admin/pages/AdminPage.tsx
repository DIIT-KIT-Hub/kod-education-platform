import { useLingui } from "@lingui/react/macro";
import { ArrowRight } from "lucide-react";
import { Link, Navigate } from "react-router";
import { hasPermission, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Icon } from "@/shared/ui/Icon";
import { PageHeader } from "@/shared/ui/PageHeader";
import { adminSectionsOf } from "@/shared/session/adminSections";
import styles from "./admin.module.css";

/**
 * The administration hub: only the sections the user has permissions for. Where there is a single one, the hub would be a
 * click without a choice, so it leads straight to that section.
 * @returns The page.
 */
export function AdminPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const sections = adminSectionsOf(user);
    const only = sections.length === 1 ? sections[0] : undefined;
    if (only) {
        return <Navigate to={only.to} replace />;
    }

    return (
        <>
            <PageHeader title={t`Адміністрування`} subtitle={t`Розділи, якими Ви керуєте.`} />
            <div className={[styles.sections, layout.stagger].join(" ")}>
                {sections.map((section) => (
                    <Link key={section.to} className={styles.section} to={section.to}>
                        <span className={styles.sectionTop}>
                            <span className={styles.tile}>
                                <Icon icon={section.icon} />
                            </span>
                            <Icon icon={ArrowRight} />
                        </span>
                        <span className={styles.sectionTitle}>{t(section.title)}</span>
                        <span className={[layout.textSm, layout.muted].join(" ")}>
                            {t(
                                section.readOnly && !hasPermission(user, section.readOnly.permission)
                                    ? section.readOnly.description
                                    : section.description,
                            )}
                        </span>
                    </Link>
                ))}
            </div>
        </>
    );
}
