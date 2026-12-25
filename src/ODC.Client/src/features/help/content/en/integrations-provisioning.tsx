import { Code, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "integrations-provisioning" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                If the organization keeps its employees in Entra ID, Okta or another system that supports SCIM 2.0, that system can create,
                change and block accounts in the cabinet by itself.
            </p>
            <h2>Create a connection</h2>
            <Steps>
                <li>
                    Open <Ui>Integrations</Ui>, the <Ui>Accounts (SCIM)</Ui> tab, and press <Ui>Create connection</Ui>.
                </li>
                <li>Enter the name of the system, the unit and the role. Every new employee gets them.</li>
                <li>
                    Choose the lifetime of the token and press <Ui>Create connection</Ui>. If the cabinet asks, confirm that it is you.
                </li>
                <li>Copy the token and the SCIM address and paste them into the settings of your system.</li>
            </Steps>
            <Warning title="The token is shown only once">
                Whoever has the token can create and block accounts. Do not send it by email or in a chat.
            </Warning>
            <h2>What the organization's system does</h2>
            <Table caption="What the system does and what happens in the cabinet" columns={["Action", "Result"]}>
                <tr>
                    <th scope="row">Adds an employee</th>
                    <td>An account with one position is created. The employee gets an invitation by email.</td>
                </tr>
                <tr>
                    <th scope="row">Changes a name, an address or a phone</th>
                    <td>The data is updated. The employee has to confirm a new address in their profile.</td>
                </tr>
                <tr>
                    <th scope="row">Turns an employee off</th>
                    <td>The account is blocked and all its sessions end.</td>
                </tr>
                <tr>
                    <th scope="row">Deletes an employee</th>
                    <td>The account is blocked and loses the position the connection gave. Documents and signatures stay.</td>
                </tr>
            </Table>
            <h2>What it cannot do</h2>
            <p>
                The system sees only the people it created. It does not change passwords, authenticators, taxpayer numbers or other
                positions. Nor does it change an account that has wider rights than the connection gives or that also works in another
                organization.
            </p>
            <h2>The token is running out or somebody may have seen it</h2>
            <p>
                Press <Ui>Issue a new token</Ui> in the row of the connection. The former one stops working at once. If you no longer need the
                connection, revoke it: the accounts it created stay.
            </p>
            <p>
                A token begins with <Code>odc_scim_</Code>. The card of a user shows which connection created them: <Ref to="admin-users-edit" />.
            </p>
            <Related topics={["integrations-keys", "admin-users-create"]} />
        </>
    );
}
