import adminOrganizationImage from "@/features/help/images/en/admin-organization.webp";
import adminOrganizationsImage from "@/features/help/images/en/admin-organizations.webp";
import { Access, Figure, Note, Ref, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "admin-organizations" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <Access permissions={["administration.all"]} />
            <p>
                The <Ui>Administration → Organizations</Ui> page shows every organization of the cabinet. Each has its own database, its own
                database accounts and its own key that encrypts its files.
            </p>
            <ul>
                <li>
                    <Ui>Status</Ui>: <Ui>Active</Ui>, <Ui>Suspended</Ui>, <Ui>Being created</Ui> or <Ui>Being deleted</Ui>. The{" "}
                    <Ui>Database not up to date</Ui> badge means the database could not be updated at the start: the organization is
                    temporarily unavailable while the others work. Tell the server's operator.
                </li>
                <li>
                    <Ui>Employees</Ui>: how many people hold positions in the organization; <Ui>Created</Ui> — when it was created.
                </li>
            </ul>
            <p>
                The top of the page sums them up: how many organizations there are, how many work or are suspended, and how many employees
                they have together.
            </p>
            <p>
                You can also get here with the <Ui>All organizations</Ui> button in the bar of the current organization at the top of every
                page.
            </p>
            <Figure
                src={adminOrganizationsImage}
                alt="The Organizations page"
                caption="Every organization: status, employees and the date of creation."
            />
            <h2>The page of an organization</h2>
            <p>
                Click the name of an organization to open its page. Everything that can be done with an organization is done only here, with
                the buttons at the top: suspend, resume, delete, replace the database passwords. <Ui>Go to the organization</Ui> opens the
                cabinet in it.
            </p>
            <ul>
                <li>
                    <strong>Four figures</strong>: employees, those who have not activated the account yet, units and documents. A card with
                    an arrow opens that section in the organization itself.
                </li>
                <li>
                    <Ui>Administrators</Ui>: the people who manage the organization's users (the administrator role or the “Manage users”
                    permission).
                </li>
                <li>
                    <Ui>Details</Ui>: the address of the organization, how many people signed in within the last 30 days, how many guests
                    from other organizations, chats and signed files it has, when it was created and changed, when the latest event
                    happened.
                </li>
                <li>
                    <Ui>Database and files</Ui>: the name and size of the database, the size and number of encrypted files, the PostgreSQL
                    roles, the schema version and when it was updated.
                </li>
                <li>
                    <Ui>People</Ui>: everyone who holds a position, with the position, unit, account status and last sign-in; with a search.
                    Manage them with <Ui>Manage users</Ui> (the users page in the organization itself).
                </li>
                <li>
                    <Ui>Latest events</Ui>: fresh entries of the organization's audit log and of the platform's log about it;{" "}
                    <Ui>Documents by status</Ui>: how many drafts, documents in signing, signed, rejected and archived.
                </li>
            </ul>
            <Figure
                src={adminOrganizationImage}
                alt="The page of an organization"
                caption="Figures, administrators, database and people of an organization."
            />
            <p>
                The database of a suspended organization is closed: people are shown from their accounts without positions, and the figures
                of the database appear after it is resumed.
            </p>
            <h2>A new organization</h2>
            <p>
                The <Ui>New organization</Ui> button opens the unit form: choose a type marked as an organization and leave the parent unit
                empty (see “<Ref to="structure-manage">Managing organizations and units</Ref>”). Saving opens the new organization's page
                with the status <Ui>Being created</Ui>: the cabinet creates its database, accounts and key in the background and adds the
                root of the structure with the type and order you chose. The page shows the current step and updates itself; it may take a
                few minutes, and you may close the page at any time — the creation goes on.
            </p>
            <Note>
                If the organization could not be created, the cabinet removes everything it had created, the page says so, and the audit log
                gets an <Ui>Organization creation failed</Ui> entry. Look for the reason in the server log and try again.
            </Note>
            <h2>Suspending and resuming</h2>
            <Steps>
                <li>
                    Open the organization's page, click <Ui>Suspend</Ui> and confirm.
                </li>
                <li>
                    Nobody can open the organization any more, it leaves the switcher, and people who work only there are signed out. The
                    data stays.
                </li>
                <li>
                    The last active organization cannot be suspended, nor can one without which nobody could administer the platform: first
                    make a person with a position in another active organization an administrator of all organizations.
                </li>
                <li>
                    To bring the organization back, click <Ui>Resume</Ui> on its page.
                </li>
            </Steps>
            <p>
                The <Ui>Change database passwords</Ui> button on the organization's page replaces the passwords of the organization's
                database accounts with random ones; the cabinet uses them at once. Do it when a password may have reached anyone else.
            </p>
            <h2>Deleting</h2>
            <Warning title="No way back">
                Only a suspended organization can be deleted. Its database, files and encryption key go away with it for good, and people
                lose access to it. The organization can be brought back only from a backup made by the server's operator.
            </Warning>
            <Steps>
                <li>
                    On the organization's page, suspend it, then click <Ui>Delete</Ui>.
                </li>
                <li>Type the organization's code to confirm.</li>
                <li>
                    Click <Ui>Schedule deletion</Ui>. To skip the wait, tick <Ui>Delete right away</Ui> and click{" "}
                    <Ui>Delete permanently</Ui>.
                </li>
            </Steps>
            <p>
                The cabinet carries out a scheduled deletion a few days later (the deletion window says how many; the server's operator sets
                the term). Until then the data is intact, and the organization's page shows the date with the buttons{" "}
                <Ui>Cancel deletion</Ui> and <Ui>Delete now</Ui>. After a cancellation the organization is suspended again and can be
                resumed.
            </p>
            <p>
                The organization's audit log does not go with it: before its database is dropped, the cabinet keeps it as an encrypted
                archive of the platform, and the audit log gets an <Ui>Audit log saved before the database was dropped</Ui> entry naming the
                file. The server's operator can read the archive.
            </p>
            <p>
                When the server could not finish the deletion at once, the organization stays <Ui>Being deleted</Ui> and the server keeps
                trying on its own. Its page shows when and why the last attempt failed: tell the server's operator.
            </p>
            <p>Each of these actions is recorded in the platform's audit log.</p>
        </>
    );
}
