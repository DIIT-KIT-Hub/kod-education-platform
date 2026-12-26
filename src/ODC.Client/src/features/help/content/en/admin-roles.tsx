import { Code, Figure, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "admin-roles" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A role is a set of permissions for a position. A person has the permissions of all their positions. Roles are shared by the
                whole cabinet, so changing a role affects every organization.
            </p>
            <h2>Create a role</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Roles and permissions</Ui> and click <Ui>New role</Ui>.
                </li>
                <li>
                    Enter a <Ui>Code</Ui> in lowercase Latin letters, such as <Code>project-manager</Code>.
                </li>
                <li>
                    Enter a <Ui>Name</Ui> and, if you need one, a <Ui>Description</Ui>.
                </li>
                <li>
                    For the head of a unit, select <Ui>Leadership position</Ui>.
                </li>
                <li>In the “Permissions” card, select everything the role should allow.</li>
                <li>
                    Click <Ui>Save</Ui>.
                </li>
            </Steps>
            <p>
                You see the message “Role saved”, and the role can be chosen for a position. The code is used to{" "}
                <Ref to="admin-import">import users</Ref>, and you can't change it later. People in a leadership position come first among
                the unit's staff, with the badge “Head”.
            </p>
            <Figure
                name="admin-role-edit"
                alt="Editing a role: code, name, description, the leadership checkbox, and permissions grouped by section of the cabinet"
                caption="Each permission has a short description."
            />
            <h2>Change a role</h2>
            <p>
                Click the role's name in the list, make your changes, and save them. The new permissions take effect within 5 minutes for
                everyone who has the role.
            </p>
            <p>
                If you take away a permission that applies to the whole cabinet, these people's sessions end and they sign in again. These
                permissions are administering all organizations, managing roles or news, and handling support requests.
            </p>
            <h2>System and custom roles</h2>
            <p>The list shows the code and type of each role, and the number of its permissions and users:</p>
            <Table caption="Types of roles" columns={["Type", "What it is", "What you can do"]}>
                <tr>
                    <th scope="row">System</th>
                    <td>
                        A <Ref to="roles-system">standard role</Ref> that the cabinet has from the start.
                    </td>
                    <td>Change its name, description, and permissions, but not delete it.</td>
                </tr>
                <tr>
                    <th scope="row">Custom</th>
                    <td>A role created by administrators.</td>
                    <td>Change or delete it.</td>
                </tr>
            </Table>
            <p>
                For example, “Head of organization” can become “Rector”. The “System administrator” role always has every permission, so its
                page has no list of permissions.
            </p>
            <Figure
                name="admin-roles"
                alt="The list of roles: the name, code, type, number of permissions, and number of users of each role"
            />
            <h2>Delete a role</h2>
            <p>
                Open a custom role and click <Ui>Delete role</Ui>. The button is unavailable while at least one user in any organization has
                the role. Assign other roles to these people first.
            </p>
            <Warning title="Who should get broad permissions">
                Anyone with the “Manage roles” permission can assign any role, including system administrator. “Administer all
                organizations” extends administrative permissions to the whole cabinet. Give these permissions only to people responsible
                for the cabinet as a whole.
            </Warning>
            <Related topics={["roles-permissions", "roles-system", "admin-users-overrides", "admin-hierarchy"]} />
        </>
    );
}
