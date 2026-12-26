import { Figure, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-list" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open the list in <Ui>Administration</Ui> → <Ui>Users</Ui>. It shows the people who hold positions in the current
                organization and its subsidiaries. To see the employees of another organization,{" "}
                <Ref to="intro-organizations">switch to it</Ref> first.
            </p>
            <h2>Find a person</h2>
            <Steps>
                <li>Type a last name, first name, or email in the search field.</li>
                <li>
                    If there are many matches, choose a status, or a unit or role under <Ui>Filters</Ui>.
                </li>
                <li>Click the person's name to open their card.</li>
            </Steps>
            <Figure
                name="admin-users"
                alt="The user list: search, filters by status, unit, and role, and a table with positions, statuses, and the last sign-in"
                caption="A person's name is the link to their card."
            />
            <p>
                The unit filter includes nested units. To see everyone in an organization, choose the organization itself.{" "}
                <Ui>Clear all</Ui> removes the filters together with the search.
            </p>
            <p>
                If a person works in several organizations, the “Position” column shows their position in yours. Without the “Manage users”
                permission, the card opens read-only.
            </p>
            <h2>Statuses and badges</h2>
            <Table caption="Account statuses in the list" columns={["Status or badge", "What it means", "What to do"]}>
                <tr>
                    <th scope="row">Active</th>
                    <td>The person can sign in to the cabinet.</td>
                    <td>Nothing.</td>
                </tr>
                <tr>
                    <th scope="row">Awaiting activation</th>
                    <td>The person hasn't set a password yet: the account is new, or the password was reset.</td>
                    <td>If the email got lost, send the invitation again.</td>
                </tr>
                <tr>
                    <th scope="row">Temporarily locked</th>
                    <td>Too many wrong codes or passwords in a row.</td>
                    <td>Wait: the lock ends by itself. If the person needs to sign in now, lift the lock on the person's card.</td>
                </tr>
                <tr>
                    <th scope="row">Blocked</th>
                    <td>An administrator closed the access.</td>
                    <td>Unblock the account when the person returns.</td>
                </tr>
                <tr>
                    <th scope="row">No 2FA</th>
                    <td>No authenticator app is linked, for example after a reset.</td>
                    <td>Nothing: the cabinet asks for it at sign-in.</td>
                </tr>
            </Table>
            <p>
                You take all these actions on the person's card. Read more: <Ref to="admin-users-security" />.
            </p>
            <h2>Buttons above the list</h2>
            <p>You see each button only if you have its permission:</p>
            <ul>
                <li>
                    <Ui>New user</Ui> — <Ref to="admin-users-create">create an account</Ref>;
                </li>
                <li>
                    <Ui>Import</Ui> — <Ref to="admin-import">add or update many people</Ref> from a file;
                </li>
                <li>
                    <Ui>Export XLSX</Ui> and <Ui>Export CSV</Ui> — <Ref to="admin-export">export the list</Ref> with the current filters.
                </li>
            </ul>
            <p>
                The platform administrator also has the <Ui>Taxpayer ID</Ui> field. It starts searching once all 10 digits are entered.
            </p>
            <Related topics={["admin-users-create", "admin-users-edit", "admin-users-security", "admin-scope"]} />
        </>
    );
}
