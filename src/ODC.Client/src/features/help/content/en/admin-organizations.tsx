import { Figure, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "admin-organizations" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open <Ui>Administration</Ui> → <Ui>Organizations</Ui> and click the name of an organization. Its page has the buttons for
                every action, and the administrators, employees and latest events.
            </p>
            <Figure
                name="admin-organizations"
                alt="The list of the cabinet's organizations: the name with the code, status, number of employees and creation date"
                caption="Above the list, you see how many organizations are active and how many are suspended."
            />
            <h2>What the status means</h2>
            <Table caption="Statuses of an organization" columns={["Status", "What it means"]}>
                <tr>
                    <th scope="row">Active</th>
                    <td>The organization is open to its employees.</td>
                </tr>
                <tr>
                    <th scope="row">Being created</th>
                    <td>The cabinet is preparing the organization. This may take a few minutes.</td>
                </tr>
                <tr>
                    <th scope="row">Suspended</th>
                    <td>Nobody can open the organization, but its data is kept.</td>
                </tr>
                <tr>
                    <th scope="row">Deletion scheduled</th>
                    <td>The data is still there, and you can cancel the deletion.</td>
                </tr>
                <tr>
                    <th scope="row">Being deleted</th>
                    <td>The cabinet is deleting the organization's data.</td>
                </tr>
                <tr>
                    <th scope="row">Database not up to date</th>
                    <td>The organization is temporarily unavailable. Tell the person who maintains the server.</td>
                </tr>
            </Table>
            <h2>How to create an organization</h2>
            <Steps>
                <li>
                    Click <Ui>New organization</Ui>.
                </li>
                <li>Fill in the name and code, and choose a type marked as an organization.</li>
                <li>
                    Click <Ui>Save</Ui>. The organization's page opens with the status “Being created”.
                </li>
            </Steps>
            <p>
                The page updates itself, and you can close it. When the status changes to “Active”, click <Ui>Go to the organization</Ui>{" "}
                and add units: <Ref to="structure-manage" />.
            </p>
            <p>
                If you see “The organization could not be created”, create it again. If this repeats, contact the person who maintains the
                server.
            </p>
            <h2>How to suspend and resume</h2>
            <p>
                On the organization's page, click <Ui>Suspend</Ui> and confirm. People who work only in this organization lose access to the
                cabinet. To bring everything back, click <Ui>Resume</Ui>.
            </p>
            <p>
                You can't suspend the last active organization. The same goes for one without which the cabinet would have no administrator
                of all organizations.
            </p>
            <Figure
                name="admin-organization"
                alt="The page of an organization: the state and the action buttons at the top, the figures and the administrators"
                caption="For a suspended organization, positions and figures are hidden until you resume it."
            />
            <h2>How to delete</h2>
            <Steps>
                <li>Suspend the organization: no other can be deleted.</li>
                <li>
                    Click <Ui>Delete</Ui> and enter the organization's code.
                </li>
                <li>
                    Click <Ui>Schedule deletion</Ui>. The window says in how many days it will happen.
                </li>
            </Steps>
            <p>
                Until that day, the organization's page has the <Ui>Cancel deletion</Ui> and <Ui>Delete now</Ui> buttons. After a
                cancellation, the organization stays suspended. To skip the wait, tick <Ui>Delete right away</Ui> when you delete it.
            </p>
            <Warning title="Deleted data doesn't come back">
                Documents, files and other data of the organization are gone for good. They can be restored only from a backup, if one was
                made on the server.
            </Warning>
            <p>
                The organization's audit log is kept in an archive on the server. If the deletion couldn't be finished, the page shows the
                reason and the cabinet tries again.
            </p>
            <h2>Database passwords</h2>
            <p>
                Click <Ui>Change database passwords</Ui> if an outsider may have learned them. Employees' passwords stay the same, and the
                cabinet keeps working.
            </p>
            <Related topics={["admin-backups", "structure-manage", "structure-organizations", "admin-audit"]} />
        </>
    );
}
