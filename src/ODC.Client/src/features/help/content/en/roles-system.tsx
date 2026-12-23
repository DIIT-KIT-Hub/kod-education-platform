import { Related, Ui } from "@/features/help/components/Manual";
import { AdministratorRoleName, SystemRoleReference } from "@/features/help/components/RoleReference";

/**
 * The manual page "roles-system" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A role is assigned together with a position. If you hold several positions, the permissions of their roles add up. The table
                shows the initial set, shared by all organizations of the cabinet.
            </p>
            <SystemRoleReference />
            <p>
                The names and permissions of the roles may have been changed since, and new roles may have been added. People with access to{" "}
                <Ui>Administration</Ui> → <Ui>Roles and permissions</Ui> see the current list.
            </p>
            <p>
                The “
                <AdministratorRoleName />” role always has every permission, and none can be taken away from it.
            </p>
            <Related topics={["roles-permissions", "admin-roles", "intro-access"]} />
        </>
    );
}
