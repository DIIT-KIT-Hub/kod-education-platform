import { Figure, Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-overview" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The menu shows <Ui>Administration</Ui> if you have at least one administrative permission. The dashboard has only the tiles
                your permissions open. If just one section is available to you, the cabinet opens it right away, without the dashboard.
            </p>
            <Figure
                name="admin"
                alt="The administration dashboard with tiles: users, roles and permissions, organizations, news, support requests, audit log"
                caption="The set of tiles depends on your permissions."
            />
            <h2>Sections and permissions</h2>
            <Table caption="Sections of the administration dashboard" columns={["Section", "What you do there", "Required permission"]}>
                <tr>
                    <th scope="row">Users</th>
                    <td>Create accounts, assign positions, block people and restore their access.</td>
                    <td>“View users”, and “Manage users” to make changes</td>
                </tr>
                <tr>
                    <th scope="row">Import and export</th>
                    <td>
                        Add users from a file or export them to one. If you can see the user list, there is no tile: the buttons are in the
                        list.
                    </td>
                    <td>“Import users” or “Export users”</td>
                </tr>
                <tr>
                    <th scope="row">Roles and permissions</th>
                    <td>Decide what each role allows.</td>
                    <td>“Manage roles”</td>
                </tr>
                <tr>
                    <th scope="row">Organizations</th>
                    <td>
                        <Ref to="admin-organizations">Suspend, resume, and delete</Ref> organizations.
                    </td>
                    <td>“Administer all organizations”</td>
                </tr>
                <tr>
                    <th scope="row">Backups</th>
                    <td>
                        Show whether the platform and the organizations have <Ref to="admin-backups">fresh backups</Ref>.
                    </td>
                    <td>“Administer all organizations”</td>
                </tr>
                <tr>
                    <th scope="row">Maintenance</th>
                    <td>
                        <Ref to="admin-maintenance">Warn people about planned work</Ref> and restrict the cabinet while it lasts.
                    </td>
                    <td>“Administer all organizations”</td>
                </tr>
                <tr>
                    <th scope="row">Organizations and units</th>
                    <td>
                        <Ref to="structure-manage">Create and change</Ref> organizations, divisions, branches, and other units.
                    </td>
                    <td>“Manage structure”</td>
                </tr>
                <tr>
                    <th scope="row">Unit types</th>
                    <td>
                        Maintain the list of <Ref to="structure-types">structure levels</Ref>: department, division, sector.
                    </td>
                    <td>“Manage structure”</td>
                </tr>
                <tr>
                    <th scope="row">Document types</th>
                    <td>
                        Set up the <Ref to="admin-document-types">fields, numbering and route</Ref> of each document type.
                    </td>
                    <td>“Document types”</td>
                </tr>
                <tr>
                    <th scope="row">Registration journals</th>
                    <td>
                        Set up the <Ref to="admin-registration-journals">journals and their indexes</Ref>.
                    </td>
                    <td>“Registration journals”</td>
                </tr>
                <tr>
                    <th scope="row">News</th>
                    <td>
                        Write and <Ref to="news-list">publish news</Ref> for the whole cabinet.
                    </td>
                    <td>“Manage news”</td>
                </tr>
                <tr>
                    <th scope="row">Support requests</th>
                    <td>Answer questions and bug reports.</td>
                    <td>“Handling support requests”</td>
                </tr>
                <tr>
                    <th scope="row">Audit log</th>
                    <td>See who changed what and when.</td>
                    <td>“Audit log”</td>
                </tr>
            </Table>
            <p>
                You change users and structure only in your own organizations. Read more: <Ref to="admin-scope" />. Roles, unit types, news,
                and support requests are shared by the whole cabinet.
            </p>
            <h2>Confirming important actions</h2>
            <p>
                Before an action that affects security, the cabinet may show the window “Confirm that it is you”. It appears when more than
                10 minutes have passed since you signed in or last confirmed. Enter the code from your authenticator app or use a passkey.
            </p>
            <p>These actions need the confirmation:</p>
            <ul>
                <li>creating or changing an account, blocking or unblocking it;</li>
                <li>resetting a password or an authenticator;</li>
                <li>checking an import file or importing users;</li>
                <li>creating, changing, or deleting a role;</li>
                <li>suspending, resuming, or deleting an organization;</li>
                <li>planning, changing, or ending the maintenance of the cabinet.</li>
            </ul>
            <h2>Unsaved changes</h2>
            <p>
                If you leave an editor without saving, the cabinet asks “Leave without saving?”. This works on the pages of a user, a role,
                a unit, a unit type, and a news post.
            </p>
            <Related topics={["admin-scope", "admin-hierarchy", "roles-permissions"]} />
        </>
    );
}
