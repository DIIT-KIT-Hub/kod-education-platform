import { Figure, Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-edit" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                To open an employee's card, click their name in the <Ref to="admin-users-list">user list</Ref>. The card holds the personal
                data, positions, permissions, and access actions.
            </p>
            <Figure
                name="admin-user-edit"
                alt="An employee's page: the status badges, personal details and the email, the positions below"
            />
            <h2>Change personal data</h2>
            <Steps>
                <li>Correct the fields in the “Personal data” card.</li>
                <li>
                    Click <Ui>Save changes</Ui>.
                </li>
            </Steps>
            <p>You see the message “Changes saved”. Two fields have special consequences:</p>
            <ul>
                <li>
                    A new email becomes the sign-in name at once. The previous address gets an email about the change. Until the owner
                    confirms the new address in their profile, the card shows “Not confirmed by the owner”.
                </li>
                <li>
                    The person must confirm a changed taxpayer ID with their key again. Until then, the cabinet doesn't accept their
                    signatures.
                </li>
            </ul>
            <h2>Change positions</h2>
            <p>
                The role defines what the person is allowed to do. The unit defines which documents they can reach and in which organization
                their administrative permissions apply.
            </p>
            <Steps>
                <li>
                    To add a position, click <Ui>Add position</Ui> and choose a <Ui>Unit</Ui> and a <Ui>Role</Ui>.
                </li>
                <li>
                    If you need one, enter a <Ui>Position title</Ui>, such as “Chief accountant”.
                </li>
                <li>
                    To remove a position, click <Ui>Remove position</Ui> next to it.
                </li>
                <li>
                    If there are several positions, mark the main one as <Ui>Primary</Ui>.
                </li>
                <li>
                    Click <Ui>Save changes</Ui>.
                </li>
            </Steps>
            <p>
                Lists and signing routes show the primary position. New permissions take effect within 5 minutes, without signing in again.
            </p>
            <p>
                If the person loses a permission that applies to the whole cabinet, their sessions end and they sign in again. These
                permissions are administering all organizations, managing roles or news, and handling support requests.
            </p>
            <h2>Badges on the card</h2>
            <Table caption="Badges at the top of an employee's card" columns={["Badge", "What it means"]}>
                <tr>
                    <th scope="row">Awaiting activation</th>
                    <td>The person hasn't set a password yet.</td>
                </tr>
                <tr>
                    <th scope="row">2FA not set up</th>
                    <td>No authenticator app is linked.</td>
                </tr>
                <tr>
                    <th scope="row">Sign-in limited</th>
                    <td>
                        There were failed attempts to sign in or activate the account. How to lift the limit:{" "}
                        <Ref to="admin-users-security" />.
                    </td>
                </tr>
                <tr>
                    <th scope="row">No taxpayer ID</th>
                    <td>The person can't sign documents until you enter the number.</td>
                </tr>
                <tr>
                    <th scope="row">No photo</th>
                    <td>The person hasn't added a profile photo yet.</td>
                </tr>
            </Table>
            <h2>If you can't change a field</h2>
            <p>
                The notice “Account in several organizations” means that the person also works elsewhere. You change only their positions in
                your organizations; the platform administrator changes the rest. Read more: <Ref to="admin-scope" />.
            </p>
            <p>
                The taxpayer ID field may say “Entered, hidden”. Only the person and an administrator who may change the whole account see
                the number.
            </p>
            <p>
                Change your own email in your <Ref to="profile-overview">profile</Ref>, not on the card.
            </p>
            <h2>Taxpayer ID confirmation</h2>
            <p>
                The “Taxpayer ID confirmation” card shows whether and when the owner signed the statement about their number. Without the
                statement, the person can't sign documents.
            </p>
            <p>
                The platform administrator also sees other accounts with the same number here. <Ui>Show the signed statements</Ui> opens
                their text and certificate details and lets you download the signature. Every such view is recorded in the audit log.
            </p>
            <Note>
                Accounts are never deleted, so the history of documents and signatures stays complete. When a person leaves,{" "}
                <Ref to="admin-users-security">block the account</Ref>.
            </Note>
            <Related topics={["admin-users-security", "admin-users-overrides", "admin-roles", "admin-scope"]} />
        </>
    );
}
