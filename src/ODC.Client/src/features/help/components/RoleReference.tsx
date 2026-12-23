import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CircleCheck } from "lucide-react";
import { Fragment } from "react";
import type { AppModule, PermissionDto } from "@/shared/api/schema";
import { moduleNames } from "@/shared/i18n/display";
import { moduleIcons } from "@/shared/lib/moduleIcons";
import { Icon } from "@/shared/ui/Icon";
import { SkeletonTable, SkeletonText } from "@/shared/ui/Skeleton";
import { helpPermissionsQuery, systemRolesQuery } from "@/features/help/api/helpApi";
import { Muted, Table } from "./Manual";
import { useManual } from "@/features/help/hooks/manualContext";

/**
 * Every permission of the cabinet by module, with a mark for those the reader has (built from the server catalog). The
 * modules are subheadings of the page, so "On this page" leads to them.
 * @returns The tables.
 */
export function PermissionReference() {
    const { t } = useLingui();
    const { has } = useManual();
    const permissions = useQuery(helpPermissionsQuery);
    if (!permissions.data) {
        return <SkeletonText lines={8} />;
    }

    const modules = new Map<AppModule, PermissionDto[]>();
    for (const permission of permissions.data) {
        modules.set(permission.module, [...(modules.get(permission.module) ?? []), permission]);
    }

    return [...modules].map(([module, items]) => (
        <Fragment key={module}>
            <h2>
                <Icon icon={moduleIcons[module]} />
                {t(moduleNames[module])}
            </h2>
            <Table caption={t`Дозволи: ${t(moduleNames[module])}`} columns={[t`Дозвіл`, t`Що дає`, t`У Вас`]}>
                {items.map((permission) => (
                    <tr key={permission.code}>
                        <th scope="row">{permission.title}</th>
                        <td>{permission.description}</td>
                        <td>{has(permission.code) ? <Icon icon={CircleCheck} label={t`Є`} /> : <Muted>—</Muted>}</td>
                    </tr>
                ))}
            </Table>
        </Fragment>
    ));
}

/**
 * The standard roles with their purpose and default permissions.
 * @returns The table.
 */
export function SystemRoleReference() {
    const { t } = useLingui();
    const { permissionTitles } = useManual();
    const roles = useQuery(systemRolesQuery);
    if (!roles.data) {
        return <SkeletonTable rows={5} columns={2} />;
    }

    return (
        <Table caption={t`Стандартні ролі`} columns={[t`Роль`, t`Призначення`, t`Стандартні дозволи`]}>
            {roles.data.map((role) => (
                <tr key={role.code}>
                    <th scope="row">{role.name}</th>
                    <td>{role.description}</td>
                    <td>{role.permissions.map((code) => permissionTitles.get(code) ?? code).join(", ")}</td>
                </tr>
            ))}
        </Table>
    );
}

/**
 * The name of the system administrator role in the interface language.
 * @returns The name.
 */
export function AdministratorRoleName() {
    const roles = useQuery(systemRolesQuery);
    return roles.data?.find((role) => role.code === "system-admin")?.name ?? "";
}
