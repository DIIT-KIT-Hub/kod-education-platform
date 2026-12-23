import { Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-overrides" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An individual permission is an exception for one person on top of what their positions allow. If several employees need the
                same set, create a <Ref to="admin-roles">separate role</Ref> instead.
            </p>
            <h2>Grant or deny a permission</h2>
            <Steps>
                <li>
                    Open the person's card in <Ui>Administration</Ui> → <Ui>Users</Ui>.
                </li>
                <li>
                    Under the positions, expand the <Ui>Individual permissions</Ui> row.
                </li>
                <li>Next to the permission, choose a value from the table below.</li>
                <li>
                    Click <Ui>Save changes</Ui>.
                </li>
            </Steps>
            <Table caption="Values of an individual permission" columns={["Value", "What it does"]}>
                <tr>
                    <th scope="row">By roles</th>
                    <td>The permission depends on the person's roles. This is the default.</td>
                </tr>
                <tr>
                    <th scope="row">Grant</th>
                    <td>The permission applies even if no role gives it.</td>
                </tr>
                <tr>
                    <th scope="row">Deny</th>
                    <td>The permission doesn't apply even if a role gives it.</td>
                </tr>
            </Table>
            <p>
                Each permission says “In effect now” or “Not in effect now”. This reflects the saved data, so a new choice shows there only
                after you save. The number next to the row's name is the person's count of exceptions.
            </p>
            <h2>How exceptions work</h2>
            <ul>
                <li>A granted permission applies in the organizations of all the person's positions.</li>
                <li>Denying has no effect on a system administrator: that role always has every permission.</li>
                <li>Changes take effect within 5 minutes, without signing in again.</li>
            </ul>
            <h2>If the row is missing</h2>
            <p>
                Only an administrator who has the “Manage roles” permission and may change the person's whole account sees the row. Read
                more: <Ref to="admin-hierarchy" />.
            </p>
            <Related topics={["roles-permissions", "admin-roles", "admin-users-edit"]} />
        </>
    );
}
