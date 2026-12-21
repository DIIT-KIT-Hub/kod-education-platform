import { Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-overrides" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The folded <Ui>Individual permissions</Ui> row under the positions on the user card (visible with the “Manage roles”
                permission) lets you grant or deny specific permissions on top of the position roles; the number beside it says how many
                such exceptions there are. Unfold it and for each permission choose:
            </p>
            <ul>
                <li>
                    <Ui>By roles</Ui> — as defined by the position roles (default);
                </li>
                <li>
                    <Ui>Grant</Ui> — the permission applies even if the roles don't give it;
                </li>
                <li>
                    <Ui>Deny</Ui> — the permission doesn't apply even if a role gives it.
                </li>
            </ul>
            <p>
                Under each permission it says “In effect now” or “Not in effect now”: whether the user has it at present, by the saved data.
                Denials don't apply to system administrators. Use individual permissions for exceptions; for typical cases, configure a role
                instead.
            </p>
        </>
    );
}
