import { Code, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "integrations-keys" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An API key is for a program that has to work with the documents of the cabinet with nobody at the screen. An accounting
                system that creates documents and follows their status is one example. The program acts on your behalf and can do no more
                than you can.
            </p>
            <h2>Create a key</h2>
            <Steps>
                <li>
                    Open <Ui>Integrations</Ui> and press <Ui>Create key</Ui>.
                </li>
                <li>Enter a name that will tell you which program it belongs to.</li>
                <li>Tick only the permissions the program really needs.</li>
                <li>Choose the lifetime. Once it is over, the key stops working by itself.</li>
                <li>
                    Press <Ui>Create key</Ui> and, if the cabinet asks, confirm that it is you.
                </li>
                <li>
                    Press <Ui>Copy</Ui> and paste the key into the settings of the program.
                </li>
            </Steps>
            <p>You will get an email about the new key. The key itself is not in it.</p>
            <Warning title="The key is shown only once">
                After you close the window, you cannot see it again. Do not send it by email or in a chat: whoever has the key works on your
                behalf.
            </Warning>
            <h2>What a key cannot do</h2>
            <p>
                A key works only in the organization where it was created. It signs no documents, opens no chats, news or profile, and
                manages no users. If you lose a permission, the key loses it too.
            </p>
            <h2>When a key stops working</h2>
            <Table caption="Why a key no longer works" columns={["Status", "What happened"]}>
                <tr>
                    <th scope="row">Revoked</th>
                    <td>You revoked the key.</td>
                </tr>
                <tr>
                    <th scope="row">Revoked by an administrator</th>
                    <td>An administrator of the organization revoked the key.</td>
                </tr>
                <tr>
                    <th scope="row">Expired</th>
                    <td>The day chosen when it was created has come.</td>
                </tr>
                <tr>
                    <th scope="row">Stopped by a change of access to the account</th>
                    <td>The password was changed, the account was blocked, or all sessions were ended.</td>
                </tr>
                <tr>
                    <th scope="row">Stopped after the cabinet was restored from a backup</th>
                    <td>The cabinet was restored from a backup.</td>
                </tr>
            </Table>
            <p>Such a key cannot be brought back. Create a new one and replace it in the program.</p>
            <h2>Revoke a key</h2>
            <p>
                Press <Ui>Revoke key</Ui> in its row and confirm. The program loses access at once. Do this as soon as the program is no
                longer needed or somebody else may have seen the key.
            </p>
            <p>
                Whoever manages the accounts of the organization sees other people's keys on the <Ui>Employees' keys</Ui> tab and can revoke
                them. The keys themselves are not there, only the beginning, such as <Code>odc_pat_</Code> and a few characters.
            </p>
            <p>
                An administrator grants the permission for keys: <Ref to="admin-roles" />.
            </p>
            <Related topics={["integrations-assistants", "integrations-webhooks", "profile-security"]} />
        </>
    );
}
