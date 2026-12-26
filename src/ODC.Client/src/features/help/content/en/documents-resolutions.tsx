import { Note, Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-resolutions" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An assignment on a document says what needs to be done, by whom and by which day. All of them are on the{" "}
                <Ref to="documents-card">document's page</Ref>, in the <Ui>Assignments</Ui> card. In paper records management, such an
                instruction of the head is called a resolution.
            </p>

            <h2>Give an assignment</h2>
            <ol>
                <li>
                    Open a document that was sent along its route, signed or approved, and press <Ui>Give an assignment</Ui>.
                </li>
                <li>Write what needs to be done.</li>
                <li>Add people. The first one becomes responsible, and you can change everyone's role.</li>
                <li>If you need to, set a due date and tick “Track”.</li>
                <li>
                    Press <Ui>Give an assignment</Ui>. The assignees are notified and get access to the document.
                </li>
            </ol>
            <Table caption="Roles in an assignment" columns={["Role", "What the person does"]}>
                <tr>
                    <th scope="row">Responsible</th>
                    <td>Reports on the work and can delegate part of it. There is one such person.</td>
                </tr>
                <tr>
                    <th scope="row">Co-executor</th>
                    <td>Reports on their own part.</td>
                </tr>
                <tr>
                    <th scope="row">For information</th>
                    <td>Sees the assignment and doesn't need to report.</td>
                </tr>
            </Table>
            <p>People with the “Give assignments” permission can give assignments, only on the documents of their own units.</p>

            <p>
                A due date can be a day or a number of working days. Working days are counted from the next day, without weekends and the
                organization's non-working days.
            </p>

            <h2>Sign an assignment with your key</h2>
            <ol>
                <li>
                    In the assignment, press <Ui>Sign assignment</Ui> and read your key.
                </li>
                <li>
                    Press <Ui>Go to the statement</Ui> and read it: it repeats the text, the assignees and the due date.
                </li>
                <li>
                    Tick the box that says you have read the statement and press <Ui>Sign the statement</Ui>.
                </li>
            </ol>
            <p>
                Only the author can sign, not a substitute. If the due date or the assignees change later, the assignment is marked{" "}
                <Ui>Changed after signing</Ui> until the author signs it again. The earlier signature and its statement are kept.
            </p>
            <Note>
                Some document types require a signature. The assignment then waits as a draft, and the assignees learn of it only once it is
                signed. This is set in <Ui>Document types</Ui>.
            </Note>

            <h2>Report on the work</h2>
            <ol>
                <li>
                    Open <Ui>Assignments</Ui> in the menu, the <Ui>My assignments</Ui> tab, and press the one you need.
                </li>
                <li>
                    Press <Ui>Report</Ui> and write what was done.
                </li>
                <li>
                    If you need to, add the documents that show it, and press <Ui>Send report</Ui>.
                </li>
            </ol>
            <p>If your report is returned, the reason is shown under it. Correct the report and send it again.</p>
            <Note>A substitute can report for an absent person. The report shows who sent it.</Note>

            <h2>Delegate part of the work</h2>
            <p>
                The responsible person presses <Ui>Delegate part</Ui> and gives an assignment to people of their own. They accept those
                reports themselves, and the due date can't be later than that of the main assignment.
            </p>

            <h2>Accept or return a report</h2>
            <p>
                The author of the assignment presses <Ui>Accept report</Ui>, or <Ui>Return report</Ui> with a reason. Once the responsible
                person's report is accepted, the assignment is done. What they delegated has to be finished or cancelled first.
            </p>

            <h2>Change an assignment</h2>
            <p>
                Until an assignment is closed, its author can change the due date and the assignees, start tracking it, stop tracking it
                with a reason, or cancel it. So can a person who manages the documents. The text can't be changed: cancel the assignment and
                give a new one.
            </p>

            <Related topics={["documents-control", "documents-card", "notifications-kinds"]} />
        </>
    );
}
