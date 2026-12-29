import { Code, Figure, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-audit" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The log keeps the important events of the cabinet: the action, who took it, when, and from which IP address. Open{" "}
                <Ui>Administration</Ui> → <Ui>Audit log</Ui>. The newest events come first, and nobody can edit the entries.
            </p>
            <Figure
                name="admin-audit"
                alt="The audit log: search, category and date filters, and a table with the time, event, user, and IP address"
                caption="The details of an event are below its name."
            />
            <h2>Find an event</h2>
            <Steps>
                <li>Type a user's name, a word from the details, or an IP address in the search field.</li>
                <li>
                    If you know what the event is about, choose a category in the <Ui>All events</Ui> filter.
                </li>
                <li>
                    To limit the period, click <Ui>Filters</Ui> and enter the dates of the period.
                </li>
            </Steps>
            <p>
                Both dates are included, and times are in Kyiv time. <Ui>Clear all</Ui> brings back the whole log. If the user is “System”,
                the cabinet itself took the action.
            </p>
            <h2>What exactly changed</h2>
            <p>
                Click the row of an event. Its page opens: who took the action, when, and from where, then every record that was added,
                modified, or deleted, with two columns: “Before” and “After”. Of a modified record you see only the changed fields at first.
                <Ui>Show all fields</Ui> opens the rest.
            </p>
            <p>
                Three asterisks <Code>***</Code> instead of a value mean that it is secret or private: a password, a key, or the text of a
                message. The log records only that it changed.
            </p>
            <h2>Events of one request</h2>
            <p>
                One action can leave several entries. They share a request code, shown on the page of an event. Click{" "}
                <Ui>All events of the request</Ui> there to see all the related events.
            </p>
            <p>
                A user who ran into an error can send you the “Request code for support” from the message. Paste the whole code into the
                search field.
            </p>
            <h2>Event categories</h2>
            <Table caption="Categories of audit log events" columns={["Category", "What is recorded", "Who sees it"]}>
                <tr>
                    <th scope="row">Documents</th>
                    <td>Creating, changing, sending for signing, signatures, declines, archiving and deleting, and saved routes.</td>
                    <td>Organization auditor</td>
                </tr>
                <tr>
                    <th scope="row">Users</th>
                    <td>Creating and changing accounts, imports, exports, blocking, and new photos.</td>
                    <td>Organization auditor, except blocking and photos</td>
                </tr>
                <tr>
                    <th scope="row">Structure</th>
                    <td>Changes to units and unit types.</td>
                    <td>Organization auditor, except unit types</td>
                </tr>
                <tr>
                    <th scope="row">File signing</th>
                    <td>Signed files, taxpayer ID confirmations, and approvals of the Trust list.</td>
                    <td>Organization auditors see only signed files</td>
                </tr>
                <tr>
                    <th scope="row">Audit log</th>
                    <td>Views of the log, archiving, and integrity checks.</td>
                    <td>Organization auditor</td>
                </tr>
                <tr>
                    <th scope="row">Other data changes</th>
                    <td>Changes that have no name of their own.</td>
                    <td>Organization auditor</td>
                </tr>
                <tr>
                    <th scope="row">Authentication</th>
                    <td>Sign-ins and failed attempts, passwords, authenticators, passkeys, activation, and ended sessions.</td>
                    <td>Platform administrator</td>
                </tr>
                <tr>
                    <th scope="row">Roles</th>
                    <td>Changed and deleted roles.</td>
                    <td>Platform administrator</td>
                </tr>
                <tr>
                    <th scope="row">News</th>
                    <td>Saved and deleted posts, and deleted comments.</td>
                    <td>Platform administrator</td>
                </tr>
                <tr>
                    <th scope="row">Organizations</th>
                    <td>Suspending, resuming, and deleting organizations.</td>
                    <td>Platform administrator</td>
                </tr>
                <tr>
                    <th scope="row">Maintenance</th>
                    <td>Maintenance scheduled, changed, started, ended, or cancelled, and the bypass.</td>
                    <td>Platform administrator</td>
                </tr>
                <tr>
                    <th scope="row">Event queue, Email queue, File storage, Platform</th>
                    <td>Technical maintenance of the cabinet.</td>
                    <td>Platform administrator</td>
                </tr>
            </Table>
            <p>Viewing the log is recorded too. You see these events only when you choose the “Audit log” category.</p>
            <h2>Whose events you see</h2>
            <p>
                An organization auditor is a person with the “Audit log” permission. They open the log of their organization together with
                its subsidiaries. Platform events, including sign-ins, blocking, and password resets, aren't in this log.
            </p>
            <p>
                The platform administrator sees every log. The <Ui>Log</Ui> field under <Ui>Filters</Ui> narrows the list to the platform,
                or to one organization with the platform's events about it.
            </p>
            <h2>Signs of password guessing</h2>
            <p>
                Watch for a series of “Failed sign-in attempt” events for one account from different addresses. The event “Suspicious use of
                a session” is a warning sign too. Contact the person and, if it wasn't them,{" "}
                <Ref to="admin-users-security">reset the password or block the account</Ref>.
            </p>
            <Related topics={["admin-users-security", "admin-scope", "roles-permissions"]} />
        </>
    );
}
