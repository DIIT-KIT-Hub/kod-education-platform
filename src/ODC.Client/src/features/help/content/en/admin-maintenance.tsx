import { Code, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "admin-maintenance" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                While the cabinet is being updated, moved, or checked, you can restrict what people do in it. Open <Ui>Administration</Ui> →{" "}
                <Ui>Maintenance</Ui>. There you warn people in advance and open the cabinet again after the work.
            </p>
            <p>
                Maintenance applies to the whole cabinet. If the work concerns one organization,{" "}
                <Ref to="admin-organizations">suspend only that one</Ref>.
            </p>
            <h2>Which mode to choose</h2>
            <Table caption="Maintenance modes" columns={["Mode", "What works", "What doesn't work"]}>
                <tr>
                    <th scope="row">Read-only</th>
                    <td>Signing in, viewing, searching, downloading files, and verifying signatures.</td>
                    <td>Creating, signing, sending, and any other change, including in the profile. Accounts can't be activated either.</td>
                </tr>
                <tr>
                    <th scope="row">Fully closed</th>
                    <td>The sign-in page. A platform administrator can sign in and manage the maintenance.</td>
                    <td>Everything else.</td>
                </tr>
            </Table>
            <p>You can announce either mode in advance. Until the start, the cabinet works as usual and only shows a warning.</p>
            <p>
                In the read-only mode, the cabinet still records sign-ins and audit log events. If not a single record may change during the
                work, the person who maintains the server has to stop the cabinet.
            </p>
            <h2>How to plan it</h2>
            <Steps>
                <li>
                    Choose the <Ui>Mode</Ui>.
                </li>
                <li>
                    In <Ui>When to start</Ui>, choose “Now” or set the day and time.
                </li>
                <li>
                    Set the <Ui>Planned end</Ui>. All times on the page are Kyiv time.
                </li>
                <li>
                    In <Ui>When to warn</Ui>, choose from when people see the warning.
                </li>
                <li>If you need to, add a message in Ukrainian and in English.</li>
                <li>
                    Decide whether to tick <Ui>End automatically at the planned time</Ui>.
                </li>
                <li>
                    Click <Ui>Schedule maintenance</Ui>. If the cabinet asks, confirm with a code from your authenticator app or a passkey.
                </li>
            </Steps>
            <p>
                The warning appears at the moment you chose, and the maintenance begins by itself. You don't have to be there at that time.
            </p>
            <p>
                Unless you tick the automatic end, a person opens the cabinet. When the planned time passes, it stays in maintenance and
                says that the work is taking longer than planned. The automatic end suits simple work after which there is nothing to check.
            </p>
            <Warning title="Everybody sees your message">
                People who haven't signed in see it too. Don't include names, passwords, or details about the server.
            </Warning>
            <p>
                There can be only one maintenance at a time. Normally it lasts 72 hours at most, and you can plan it up to 90 days ahead.
                The person who maintains the server can change these limits.
            </p>
            <h2>How to change, cancel, or end it</h2>
            <ul>
                <li>
                    <strong>Before the start</strong>, you can change everything or click <Ui>Cancel maintenance</Ui>. The warning then
                    disappears, and the cabinet keeps working.
                </li>
                <li>
                    <strong>After the start</strong>, you can change the mode, the planned end, the way it ends, and the message. The start
                    and the announcement no longer change.
                </li>
                <li>
                    <strong>When everything is ready</strong>, click <Ui>End maintenance</Ui>. The cabinet opens for everybody, even before
                    the planned time.
                </li>
            </ul>
            <p>
                To correct the plan, click <Ui>Change</Ui>. If the work takes longer, move the planned end before it passes.
            </p>
            <p>
                You may see the message “Someone else has just changed the maintenance”. What you entered stays in the form: compare it with
                the current plan and save again.
            </p>
            <h2>What people see</h2>
            <ul>
                <li>
                    <strong>After the announcement</strong>: a banner with the mode and the time. People can hide it, but it returns an hour
                    before the start, or earlier if the time or the mode changes.
                </li>
                <li>
                    <strong>In the last hour</strong>: a warning with the minutes left. It can't be hidden.
                </li>
                <li>
                    <strong>In the read-only mode</strong>: a permanent reminder of the time until which the cabinet is view only.
                </li>
                <li>
                    <strong>While the cabinet is closed</strong>: a page that says when it should be back.
                </li>
            </ul>
            <p>
                When the maintenance ends, open pages come back by themselves, without a reload. If a change couldn't be saved, what was
                typed stays in the form. People shouldn't close the page: once the maintenance ends, they just save again.
            </p>
            <p>
                The cabinet doesn't accept a signature sent after the start and explains why. The signing turn ends by itself within 10
                minutes, and the document has to be signed after the maintenance.
            </p>
            <p>
                People <Ref to="documents-external">invited to sign without an account</Ref> can see the document in the read-only mode, but
                can't sign it. The invitation isn't extended by itself: the document's author moves its deadline if needed.
            </p>
            <h2>How to check the cabinet before opening it</h2>
            <p>
                A platform administrator can turn on the bypass and work while the cabinet is closed to others. This is possible only after
                the maintenance has begun.
            </p>
            <Steps>
                <li>
                    On the maintenance page, click <Ui>Work in bypass</Ui> and confirm that it is you.
                </li>
                <li>Check what was changed during the work.</li>
                <li>
                    Click <Ui>Turn off the bypass</Ui> on the strip shown on every page.
                </li>
                <li>End the maintenance.</li>
            </Steps>
            <p>The bypass works only for your current sign-in. It ends when you sign out or when the maintenance ends.</p>
            <Warning title="The bypass is only for checking">
                Don't do your usual work with it. If the cabinet is being moved, your changes may disappear.
            </Warning>
            <h2>Programs and background work</h2>
            <Table caption="Programs and background work during maintenance" columns={["What", "Read-only", "Fully closed"]}>
                <tr>
                    <th scope="row">API keys, AI assistants, the system that keeps the accounts</th>
                    <td>They read data but change nothing.</td>
                    <td>They get the answer 503 and the time to try again.</td>
                </tr>
                <tr>
                    <th scope="row">The public check of a document by its code</th>
                    <td>It works.</td>
                    <td>It tells about the maintenance and never says that the document wasn't found.</td>
                </tr>
                <tr>
                    <th scope="row">Webhooks, queued emails, backups</th>
                    <td>They are still sent and made.</td>
                    <td>They are still sent and made.</td>
                </tr>
                <tr>
                    <th scope="row">Reminders, notifications by email, digests</th>
                    <td>They wait for the end.</td>
                    <td>They wait for the end.</td>
                </tr>
            </Table>
            <p>The cabinet sends what waited gradually, within a few minutes after the end. Nothing arrives twice.</p>
            <h2>The audit log and emails</h2>
            <p>
                The <Ref to="admin-audit">audit log</Ref> keeps these events:
            </p>
            <ul>
                <li>“Maintenance scheduled”, “Maintenance changed”, “Maintenance cancelled”;</li>
                <li>“Maintenance started”, “Maintenance ended”;</li>
                <li>“Maintenance bypass turned on”, “Maintenance bypass turned off”.</li>
            </ul>
            <p>
                Every platform administrator with a confirmed email address gets an email about each change of the maintenance. If you
                didn't expect it, find out who made the change. The cabinet emails nobody else about this.
            </p>
            <h2>If the page can't be opened</h2>
            <p>
                When nobody can sign in to the cabinet, the person who maintains the server manages the maintenance. There are commands for
                this:
            </p>
            <ul>
                <li>
                    <Code>maintenance status</Code> shows whether a maintenance is under way;
                </li>
                <li>
                    <Code>maintenance on read-only</Code> or <Code>maintenance on full</Code> begins or plans one;
                </li>
                <li>
                    <Code>maintenance until</Code> moves the planned end;
                </li>
                <li>
                    <Code>maintenance off</Code> ends or cancels it.
                </li>
            </ul>
            <p>
                The server documentation describes them in the file <Code>docs/DEPLOYMENT.md</Code>. If the cabinet is stopped altogether,
                people see a simple page saying that it is temporarily unavailable, without the time of return.
            </p>
            <h2>Good practice</h2>
            <ul>
                <li>Warn people at least a day ahead, and several days ahead of long work.</li>
                <li>
                    Write a <Ref to="news-editor">news post</Ref> about important work too.
                </li>
                <li>Choose the read-only mode when it is enough: people can still find the document they need.</li>
                <li>Plan the work for a time when few people use the cabinet.</li>
                <li>Check the cabinet first, then end the maintenance.</li>
                <li>Cancel the maintenance if the work won't take place.</li>
            </ul>
            <Related topics={["admin-backups", "admin-organizations", "news-editor", "admin-audit"]} />
        </>
    );
}
