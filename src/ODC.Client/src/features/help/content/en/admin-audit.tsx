import adminAuditImage from "@/features/help/images/en/admin-audit.webp";
import { Code, Figure, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-audit" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                <Ui>Administration</Ui> → <Ui>Audit log</Ui> — a timeline of important events: who did what, when, and from which IP
                address.
            </p>
            <Figure
                src={adminAuditImage}
                alt="The audit log"
                caption="The audit log: who did what and when; filters by category and dates."
            />
            <ul>
                <li>Search by user name, details or IP.</li>
                <li>
                    Log filter: <Ui>All logs</Ui>, <Ui>Platform</Ui> (accounts, catalogs, requests, organizations) or one organization — its
                    log together with the platform's entries about it. The <Ui>Full log</Ui> button on an organization's page leads here.
                </li>
                <li>
                    Category filter: <Ui>All events</Ui> or one category, from “Authentication” and “Documents” to “Other data changes”. The
                    platform's categories (“Authentication”, “Roles”, “Organizations”, “Event queue”, “Email queue”, “File storage”,
                    “Platform”) are shown only to the administrator of all organizations.
                </li>
                <li>
                    Period: <Ui>From date</Ui> and <Ui>To date</Ui> (inclusive). Dates are calendar days in Kyiv time, as are the event
                    times in the table: “to 25.10” covers events up to 23:59 on October 25, Kyiv time. <Ui>Clear filters</Ui> removes every
                    filter and the search.
                </li>
                <li>
                    Columns “Time” (newest first), “Event” (with details), “User” (the photo, name and place of work: position, unit,
                    organization), “IP” and, for the administrator of all organizations, “Log” (the platform or the organization's code).
                    “System” is an action of the cabinet itself. There are 10 entries per page at first; you can change the number.
                </li>
                <li>
                    The <Ui>Changes</Ui> button under an event shows what exactly the action changed: every record it added, changed or
                    removed, with all its fields <Ui>Before</Ui> and <Ui>After</Ui>; the changed fields are highlighted and listed first.
                    When a record is about a person, their photo, name and place of work are shown above it. Secrets (database passwords,
                    keys, hashes, codes) never reach the log or show as <Code>***</Code>.
                </li>
            </ul>
            <Table>
                <thead>
                    <tr>
                        <th>Category</th>
                        <th>Events</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>Authentication</td>
                        <td>
                            Signed in (with details: “Password + authenticator”, “Password + recovery code”, “Passkey …”), Passkey added,
                            Passkey removed, Failed sign-in attempt, Sign-in locked after failed attempts, Signed out, Authenticator
                            enrolled, Authenticator replaced, Authenticator reset, Authenticator setup code sent, Recovery codes
                            regenerated, Recovery code used, Action confirmed with the second factor, Password changed, Password reset,
                            Activation code sent, Wrong activation code, Activation locked after wrong codes, Account activated, Address
                            confirmation code sent, Address confirmed, Sessions ended, Suspicious use of a sign-in (a sign-in token was
                            copied or used twice).
                        </td>
                    </tr>
                    <tr>
                        <td>Users</td>
                        <td>
                            User created, User updated, User status changed, Users imported, Users exported, Profile photo changed,
                            Addresses of accounts elsewhere refused, The operator appointed a platform administrator, Account anonymized.
                        </td>
                    </tr>
                    <tr>
                        <td>Roles</td>
                        <td>Role changed, Role deleted.</td>
                    </tr>
                    <tr>
                        <td>Structure</td>
                        <td>Structure changed, Unit type changed, Unit type deleted.</td>
                    </tr>
                    <tr>
                        <td>Documents</td>
                        <td>
                            Document created, Document updated (with the new file name and the number of annulled signatures), Document sent
                            for signing, Document withdrawn, Document signed (with the format, provider and certificate number), Signing
                            declined, Document archived, Document restored from the archive, Document deleted, Route saved, Saved route
                            changed, Saved route deleted.
                        </td>
                    </tr>
                    <tr>
                        <td>News</td>
                        <td>Post saved, Post deleted, Comment deleted.</td>
                    </tr>
                    <tr>
                        <td>File signing</td>
                        <td>
                            Files signed, Signed file deleted, Signed file deleted after leaving the organization, Taxpayer ID confirmed by
                            signature, Refused: the taxpayer ID is already confirmed in another account, Signed taxpayer ID statements
                            viewed, Trust list approved.
                        </td>
                    </tr>
                    <tr>
                        <td>Organizations</td>
                        <td>
                            Organization suspended, Organization resumed, Organization deletion scheduled, Organization deletion cancelled,
                            Organization deleted, Organization database passwords changed, Organization creation failed, Audit log saved
                            before the database was dropped, Damaged audit archive set aside on deletion, Organization restored from a
                            backup.
                        </td>
                    </tr>
                    <tr>
                        <td>Audit log</td>
                        <td>
                            Audit log viewed, Audit log archived, Audit chain key created, Audit log chain broken, Audit log chain verified:
                            intact, Audit log accepted after a break.
                        </td>
                    </tr>
                    <tr>
                        <td>Event queue</td>
                        <td>Event returned to the queue, Event discarded from the queue.</td>
                    </tr>
                    <tr>
                        <td>Email queue</td>
                        <td>
                            Email returned to the queue, Sending of the emails waiting in the queue resumed, Email discarded from the queue.
                        </td>
                    </tr>
                    <tr>
                        <td>File storage</td>
                        <td>Platform file key created, Platform file key declared lost, File key added, Previous file key removed.</td>
                    </tr>
                    <tr>
                        <td>Platform</td>
                        <td>Platform restored from a backup.</td>
                    </tr>
                    <tr>
                        <td>Other data changes</td>
                        <td>
                            Data changed — changes without a name of their own; the kinds of data that changed are named under the event.
                        </td>
                    </tr>
                </tbody>
            </Table>
            <p>
                A series of “Failed sign-in attempt” events for one account from different IP addresses may indicate password guessing —
                check whether the user has 2FA enabled and, if needed, reset the password: the user sets a new one through the activation.
            </p>
        </>
    );
}
