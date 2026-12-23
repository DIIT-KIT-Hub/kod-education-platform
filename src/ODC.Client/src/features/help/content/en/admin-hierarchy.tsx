import { Ref, Related, Table } from "@/features/help/components/Manual";

/**
 * The manual page "admin-hierarchy" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An administrator can't manage a person who has more permissions, or give anyone more permissions than they have themselves.
                A few more limits protect your own account and access to the cabinet.
            </p>
            <h2>If the cabinet refuses</h2>
            <Table caption="Refusal messages and what to do about them" columns={["Message", "Reason", "What to do"]}>
                <tr>
                    <th scope="row">“This account has more permissions than you…”</th>
                    <td>The person has a permission you don't have. It may come from another organization.</td>
                    <td>Contact an administrator with broader permissions.</td>
                </tr>
                <tr>
                    <th scope="row">“You cannot assign the role “…”…”</th>
                    <td>The role grants more permissions than you have.</td>
                    <td>Choose another role or contact someone who manages roles.</td>
                </tr>
                <tr>
                    <th scope="row">“This address cannot be used…”</th>
                    <td>The account with this address doesn't belong to your organizations.</td>
                    <td>Check the address. If it's correct, contact an administrator of all organizations.</td>
                </tr>
                <tr>
                    <th scope="row">“After this change nobody could administer the platform…”</th>
                    <td>The cabinet would be left without an administrator of all organizations.</td>
                    <td>First give these permissions to one more person with an activated account.</td>
                </tr>
            </Table>
            <h2>Your own account</h2>
            <p>
                You can't block yourself. Change your own password, authenticator and email in your profile, not on the user card:{" "}
                <Ref to="profile-security" />, <Ref to="profile-overview" />.
            </p>
            <h2>Individual permissions</h2>
            <p>
                Only someone with the “Manage roles” permission changes the individual permissions of a person. More:{" "}
                <Ref to="admin-users-overrides" />.
            </p>
            <h2>Confirming again</h2>
            <p>
                When you change accounts, roles or organizations, the “Confirm that it is you” window may appear. Enter a code from the
                authenticator app or use a passkey. For the next 10 minutes, the cabinet won't ask again in this browser.
            </p>
            <Related topics={["admin-scope", "admin-users-security", "admin-audit"]} />
        </>
    );
}
