import adminImage from "@/features/help/images/en/admin.webp";
import { Figure, Ref, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-overview" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The <Ui>Administration</Ui> menu item is visible to users with at least one administrative permission. If only one section
                is open to you, it opens at once. Otherwise you see a page of tiles, each shown only if you have the matching permission:
            </p>
            <Figure src={adminImage} alt="The administration page" caption="Administration: the sections your permissions open." />
            <Table>
                <thead>
                    <tr>
                        <th>Tile</th>
                        <th>What it contains</th>
                        <th>Required permission</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>Users</td>
                        <td>Accounts, positions, blocking, password and 2FA resets.</td>
                        <td>View users</td>
                    </tr>
                    <tr>
                        <td>Import and export</td>
                        <td>Bulk adding of users from XLSX/CSV and exporting them.</td>
                        <td>Import users or Export users (with “View users” there is no tile: import and export are in the user list)</td>
                    </tr>
                    <tr>
                        <td>Roles and permissions</td>
                        <td>The permission sets that positions give.</td>
                        <td>Manage roles</td>
                    </tr>
                    <tr>
                        <td>Organizations</td>
                        <td>
                            Organizations' databases: status, suspension, deletion, passwords (see “
                            <Ref to="admin-organizations">Organizations: databases, suspension, deletion</Ref>”).
                        </td>
                        <td>Administer all organizations</td>
                    </tr>
                    <tr>
                        <td>Organizations and units</td>
                        <td>
                            Organizations and their units: departments, divisions, branches (see “
                            <Ref to="structure-manage">Managing organizations and units</Ref>”).
                        </td>
                        <td>Manage structure</td>
                    </tr>
                    <tr>
                        <td>Unit types</td>
                        <td>
                            Names of the structure levels: organization, department, division, sector… (see “
                            <Ref to="structure-types">Unit types</Ref>”).
                        </td>
                        <td>Manage structure</td>
                    </tr>
                    <tr>
                        <td>News</td>
                        <td>
                            Announcements of the cabinet that every user sees in every organization (see “
                            <Ref to="news-list">Managing posts</Ref>”).
                        </td>
                        <td>Manage news</td>
                    </tr>
                    <tr>
                        <td>Requests</td>
                        <td>Bugs, suggestions and questions from users: answers, assignees, status.</td>
                        <td>Handling requests</td>
                    </tr>
                    <tr>
                        <td>Audit log</td> <td>Who changed what and when: permissions, accounts, documents.</td>
                        <td>Audit log</td>
                    </tr>
                </tbody>
            </Table>
            <p>
                You manage users and structure only in the organizations of your positions — see “
                <Ref to="admin-scope">Administration within organizations</Ref>”. The news is shared by the whole cabinet.
            </p>
            <p>
                If you have changed something on the page of a user, a role, a unit, a unit type or a post and leave it without saving, the
                cabinet asks “Leave without saving?”.
            </p>
        </>
    );
}
