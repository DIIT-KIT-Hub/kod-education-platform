import { Note, Ref, Related, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "admin-backups" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The <Ui>Administration</Ui> → <Ui>Backups</Ui> page shows whether the platform and every organization have a fresh backup.
                The platform's backup holds the accounts, news, support requests, and keys. An organization's backup holds its documents,
                chats, and files.
            </p>
            <h2>Whether everything is in order</h2>
            <p>
                In the <Ui>Newest backups</Ui> table, those that need attention come first. The <Ui>Status</Ui> column says why:
            </p>
            <ul>
                <li>the last attempt failed;</li>
                <li>the backup is out of date: there has been no newer one for a long time;</li>
                <li>the backup is incomplete: the server couldn't read some of the files;</li>
                <li>there are no backups yet.</li>
            </ul>
            <p>
                Below, the <Ui>All backups</Ui> list shows the time, size, and result of every attempt, and why it failed. If failures
                repeat, pass the reason on to the person who maintains the server.
            </p>
            <Note>
                Daily backups are turned on by the person who maintains the server. The text above the table says whether they are on and at
                what time they are made.
            </Note>
            <h2>How to make a backup now</h2>
            <Steps>
                <li>
                    Find the platform or the organization in the table and click <Ui>Back up now</Ui>. The{" "}
                    <Ref to="admin-organizations">organization's page</Ref> has a button for this too.
                </li>
                <li>If the cabinet asks, confirm with a code from your authenticator app or a passkey.</li>
                <li>Wait for the result in the list. You can close the page: the server makes the backup.</li>
            </Steps>
            <h2>How to restore data</h2>
            <p>
                There is no restore button on purpose: restoring replaces everything written since the backup was made. The person who
                maintains the server does it with a separate command.
            </p>
            <Warning title="A backup on the same server doesn't help if the server is lost">
                Agree with the person who maintains the server that backups are regularly copied to another storage device.
            </Warning>
            <Related topics={["admin-organizations", "admin-audit"]} />
        </>
    );
}
