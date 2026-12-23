import { Ref, Related, Ui } from "@/features/help/components/Manual";
import { PermissionReference } from "@/features/help/components/RoleReference";

/**
 * The manual page "roles-permissions" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A permission opens a section or an action. You have the permissions of the roles of all your positions, and an administrator
                can add or take away single permissions just for you. The <Ui>You have it</Ui> column shows which of them you already have.
            </p>
            <p>
                If you lack a permission you need, ask your organization's administrator to add it. Whose documents each viewing permission
                opens is explained on the page <Ref to="documents-visibility" />.
            </p>
            <PermissionReference />
            <Related topics={["roles-system", "intro-access", "documents-visibility"]} />
        </>
    );
}
