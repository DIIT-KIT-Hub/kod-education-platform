import { Ref, Related, Table } from "@/features/help/components/Manual";

/**
 * The manual page "admin-scope" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An administrator's permission applies in the organization of the position whose role grants it. It covers all units of that
                organization and its nested organizations. For example, you manage users in one organization and have a regular position in
                another. Then you don't change the people of the second one.
            </p>
            <p>
                The “Administer all organizations” permission removes this limit. Of the ready-made roles, only “System administrator” has
                it.
            </p>
            <h2>Who can do what</h2>
            <Table
                caption="What an administrator of one organization and of all organizations can do"
                columns={["Action", "Organization administrator", "Administrator of all organizations"]}
            >
                <tr>
                    <th scope="row">View and export users</th>
                    <td>Those who have a position in this organization.</td>
                    <td>In every organization, and also those without any position.</td>
                </tr>
                <tr>
                    <th scope="row">Assign positions</th>
                    <td>In the units of their own organization.</td>
                    <td>In any unit.</td>
                </tr>
                <tr>
                    <th scope="row">Change personal data, block, reset the password and authenticator</th>
                    <td>If all positions of the person are in this organization.</td>
                    <td>For people from all organizations.</td>
                </tr>
                <tr>
                    <th scope="row">Import users</th>
                    <td>Only into the units of their own organization. Every new person must have a position.</td>
                    <td>Into any units, also without positions.</td>
                </tr>
                <tr>
                    <th scope="row">Change the structure</th>
                    <td>Units and subsidiary organizations within their own.</td>
                    <td>Also creates top-level organizations and maintains the catalog of types.</td>
                </tr>
                <tr>
                    <th scope="row">Read the audit log</th>
                    <td>The log of their own organization together with nested ones.</td>
                    <td>The logs of all organizations and of the cabinet itself.</td>
                </tr>
            </Table>
            <h2>A person from several organizations</h2>
            <p>
                The card of such a person is marked “Account in several organizations”. You change only their positions in your
                organization. To change anything else, contact an administrator of all organizations.
            </p>
            <h2>A person who is leaving</h2>
            <p>
                An organization administrator can't take away a person's last position. To end their access, block the account:{" "}
                <Ref to="admin-users-security" />.
            </p>
            <h2>Permissions for the whole cabinet</h2>
            <p>
                The “Manage news”, “Handling support requests” and “Manage roles” permissions apply in all organizations at once. Only
                someone who has “Manage roles” can grant them.
            </p>
            <Related topics={["admin-hierarchy", "admin-users-edit", "structure-organizations"]} />
        </>
    );
}
