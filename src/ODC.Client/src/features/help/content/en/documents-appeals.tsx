import { Note, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-appeals" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                <Ui>Citizens' appeals</Ui> is where letters from people to the organization are registered. Don't confuse them with requests
                to the cabinet's support: those live in <Ui>Support</Ui>.
            </p>
            <p>
                An assignee sees this section in the menu while they have an appeal that isn't closed. No separate permission is needed. If
                you see other people's appeals too, press <Ui>Only mine</Ui> to keep just yours in the list.
            </p>

            <h2>Register an appeal</h2>
            <Steps>
                <li>
                    Open <Ui>Citizens' appeals</Ui> in the menu and press <Ui>Register an appeal</Ui>.
                </li>
                <li>Choose the kind and the way of receipt. The form shows only the fields you need.</li>
                <li>Enter the day of receipt. The cabinet tells you at once when the answer is due.</li>
                <li>Write a subject without personal data. Names and details go into the content and the applicant's data.</li>
                <li>Choose the responsible unit and, if you already know, the assignee.</li>
                <li>
                    Press <Ui>Register an appeal</Ui>. It gets an index in the journal of its kind.
                </li>
            </Steps>
            <p>
                If the applicant didn't sign it, tick <Ui>Unsigned appeal</Ui>. The cabinet records it but doesn't start the work on it.
            </p>

            <h2>Watch the deadline</h2>
            <Table caption="Deadlines the cabinet counts" columns={["What came", "Deadline", "Longest deadline"]}>
                <tr>
                    <th scope="row">A proposal, a statement or a complaint</th>
                    <td>A month from the day of registration</td>
                    <td>45 days</td>
                </tr>
                <tr>
                    <th scope="row">The same, with no additional study</th>
                    <td>15 days from the day of registration</td>
                    <td>45 days</td>
                </tr>
                <tr>
                    <th scope="row">An information request</th>
                    <td>5 working days from the receipt</td>
                    <td>20 working days</td>
                </tr>
                <tr>
                    <th scope="row">An urgent request</th>
                    <td>48 hours from the receipt</td>
                    <td>20 working days</td>
                </tr>
            </Table>
            <p>
                The assignee is reminded before the deadline and after it. To extend it, tell the applicant first, then press{" "}
                <Ui>Extend the deadline</Ui>. An overdue appeal can't be extended.
            </p>
            <Note>The cabinet only counts the days. Check the deadlines against the law in force before you start.</Note>

            <h2>Give the answer</h2>
            <Steps>
                <li>
                    Create the answer in <Ui>Documents</Ui> and send it to be signed.
                </li>
                <li>
                    On the page of the appeal press <Ui>Choose the document</Ui> and find the answer.
                </li>
                <li>Wait for the signature. The appeal becomes “Answered” by itself.</li>
                <li>
                    Press <Ui>Close the appeal</Ui> and enter the outcome.
                </li>
            </Steps>
            <p>If you answered in person, close the appeal without a document. Enter the day and how you answered.</p>
            <p>
                If the matter belongs to another body, send it a letter and press <Ui>Forward to the proper body</Ui>. You have five days
                from the receipt.
            </p>

            <h2>Who sees the applicant</h2>
            <p>
                The assignee, the registrar and the responsible unit see the name, the contacts and the content. Other people with access to
                the section see the subject, the status and the deadline.
            </p>
            <p>
                Once an appeal is closed, you can press <Ui>Erase personal data</Ui> and confirm it with a code. The cabinet also does it by
                itself when the retention period ends. The documents of the appeal don't change, so take care of them separately.
            </p>

            <h2>Make a report</h2>
            <p>
                Press <Ui>Report</Ui>, choose a period and save the table with <Ui>Export XLSX</Ui> or <Ui>Export CSV</Ui>. It doesn't
                replace the state statistical form.
            </p>

            <Related topics={["admin-appeals", "documents-registration", "notifications-kinds"]} />
        </>
    );
}
