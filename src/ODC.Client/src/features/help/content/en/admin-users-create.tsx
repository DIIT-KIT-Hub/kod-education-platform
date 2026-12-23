import { Figure, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-create" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You don't make up or hand over a password: the person gets an invitation and sets their own. If you have many people to add,{" "}
                <Ref to="admin-import">import them from a file</Ref>.
            </p>
            <h2>Add an employee</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Users</Ui> and click <Ui>New user</Ui>.
                </li>
                <li>
                    Fill in <Ui>Last name</Ui>, <Ui>First name</Ui>, and <Ui>Email (sign-in name)</Ui>.
                </li>
                <li>
                    If the person will sign documents, enter their <Ui>Taxpayer ID</Ui>.
                </li>
                <li>
                    In the “Positions” card, choose a <Ui>Unit</Ui> and a <Ui>Role</Ui>, and enter a <Ui>Position title</Ui> if you need
                    one.
                </li>
                <li>
                    If the person has several positions, click <Ui>Add position</Ui> and fill in the next one.
                </li>
                <li>
                    Click <Ui>Create account</Ui>.
                </li>
            </Steps>
            <p>The cabinet sends the invitation and opens the employee's card with the status “Awaiting activation”.</p>
            <Figure
                name="admin-user-new"
                alt="The new user form: personal details with the taxpayer ID and the email, the positions below"
                caption="The form has no password field: the person sets their own."
            />
            <h2>Why the taxpayer ID matters</h2>
            <p>
                The taxpayer ID (RNOKPP) is the 10-digit number of a person in the Ukrainian taxpayer register. Without it, the person can't
                sign documents. It must match the number in the certificate of their key.
            </p>
            <p>
                A number can belong to one account only. Before the first signature, the person confirms it with their own key. Read more:{" "}
                <Ref to="signing-how" />.
            </p>
            <h2>What the employee does next</h2>
            <p>
                The address receives the email “Your ODC account has been created” with the button “Activate the account”. The person
                confirms the email with a code, sets a password, links an authenticator app, and adds a photo. Read more:{" "}
                <Ref to="account-activation" />.
            </p>
            <p>
                If the email doesn't arrive, <Ref to="admin-users-security">send the invitation again</Ref>. The person can also do without
                the email: the sign-in page has an <Ui>Activate</Ui> button.
            </p>
            <h2>If the account can't be created</h2>
            <Table caption="Messages when creating an account" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“A user with this email already exists.”</th>
                    <td>Find the person in the list and add a position on their card.</td>
                </tr>
                <tr>
                    <th scope="row">“This address cannot be used…”</th>
                    <td>
                        Check that the address is typed correctly. If it is, ask the platform administrator. The number of such attempts a
                        day is limited.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“Assign at least one position in a unit of your organization…”</th>
                    <td>Add a position. Only the platform administrator can create an account without positions.</td>
                </tr>
                <tr>
                    <th scope="row">“You cannot assign the role…”</th>
                    <td>
                        The role grants more permissions than you have. Choose another one, or ask an administrator with broader{" "}
                        <Ref to="admin-hierarchy">authority</Ref>.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“The taxpayer ID has a mistake: the check digit does not match…”</th>
                    <td>Compare the number with the person's document: one of the digits is wrong.</td>
                </tr>
                <tr>
                    <th scope="row">“This taxpayer ID is already on another person's account…”</th>
                    <td>Check the number. If it is right, ask the platform administrator, who can find the other account.</td>
                </tr>
            </Table>
            <Related topics={["account-activation", "admin-users-edit", "admin-users-security", "admin-scope"]} />
        </>
    );
}
