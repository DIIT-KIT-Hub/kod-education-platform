import { Note, Ref, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-control" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The <Ui>Assignment tracking</Ui> page shows the tracked <Ref to="documents-resolutions">assignments</Ref> on the documents
                you can view. In the menu it is <Ui>Tracking</Ui> in the documents section.
            </p>

            <h2>What you see now</h2>
            <ul>
                <li>
                    <Ui>In progress now</Ui> — there is no report yet.
                </li>
                <li>
                    <Ui>Overdue now</Ui> — there is no report and the due date has passed.
                </li>
                <li>
                    <Ui>Due soon</Ui> — the last day is near.
                </li>
                <li>
                    <Ui>Reports to review</Ui> — the responsible person has reported, and the author hasn't decided yet.
                </li>
            </ul>
            <p>Press a figure to open the list of these assignments.</p>

            <h2>What was done over a period</h2>
            <p>
                Choose 30, 90 or 365 days. An assignment is done in time when the responsible person gave the accepted report no later than
                the last day. How long the author took to review it doesn't count.
            </p>

            <p>
                <Ui>Not done by the due date</Ui> — the last day fell within the period and has passed, and there is still no report.
            </p>

            <h2>What is no longer tracked</h2>
            <p>
                The <Ui>No longer tracked</Ui> table shows who stopped tracking an assignment in the period, when and why.
            </p>

            <h2>Units and people</h2>
            <p>
                The tables show the same figures by unit and by person. An assignment counts for its responsible person, and their unit is
                that of the primary position they hold now.
            </p>

            <h2>Working days</h2>
            <p>
                Lists and files show how many working days are left until the due date or have passed since. They follow the organization's
                calendar of non-working days, shared with citizens' appeals.
            </p>

            <h2>Save the list to a file</h2>
            <p>
                Press <Ui>Export</Ui> and choose a <Ref to="exchange">format</Ref>. To save only a part, such as the overdue ones, open
                their list first.
            </p>
            <Note>Every export is recorded in the audit log.</Note>

            <Related topics={["documents-resolutions", "documents-overview", "documents-visibility"]} />
        </>
    );
}
