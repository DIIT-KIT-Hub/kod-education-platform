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
                <li>
                    Under <Ui>Check how it is drawn up</Ui> tick what is missing. You can also plan the return to the applicant there.
                </li>
                <li>Choose the responsible unit and, if you already know, the assignee.</li>
                <li>
                    Press <Ui>Register an appeal</Ui>. It gets an index in the journal of its kind.
                </li>
            </Steps>
            <p>
                Register a corrected appeal as a new one. In <Ui>Previous appeal</Ui> find the one you returned.
            </p>
            <p>
                If the applicant didn't sign it, tick <Ui>Unsigned appeal</Ui>. The cabinet records it but doesn't start the work on it.
            </p>

            <h2>Watch the deadline</h2>
            <Table caption="Deadlines the cabinet counts" columns={["What came", "Deadline", "Longest deadline"]}>
                <tr>
                    <th scope="row">A proposal, a statement or a complaint</th>
                    <td>A month from the day it came in</td>
                    <td>45 days</td>
                </tr>
                <tr>
                    <th scope="row">The same, with no additional study</th>
                    <td>15 days from the day it came in</td>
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
                    <td>Can't be extended</td>
                </tr>
            </Table>
            <p>
                A deadline that falls on a day off doesn't move. The card shows the last working day before it. The assignee is reminded
                before the deadline and after it.
            </p>
            <p>
                To extend the deadline, tell the applicant first, then press <Ui>Extend the deadline</Ui>. The cabinet sends nothing to the
                applicant.
            </p>
            <ul>
                <li>Tell of the extension of a request in writing, within five working days of the receipt. It can be extended once.</li>
                <li>Tell of the extension of an appeal before its deadline ends. Enter the head or the deputy who decided it.</li>
                <li>If you told the applicant in time but didn't record it, you can do so later. The cabinet refuses a late notice.</li>
            </ul>
            <Note>
                The cabinet only counts the days, reminds and records. Check the deadlines against the law in force before you start.
            </Note>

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
            <p>
                An answer is a document signed or approved in the cabinet after the appeal came in. If the document was declined, correct
                it and send it again, or choose another one.
            </p>
            <p>
                If you answered in person, close the appeal without a document. Enter the day and how you answered. An urgent request also
                needs the time, because its term is counted in hours.
            </p>

            <h2>Return or forward it</h2>
            <p>The cabinet only records these steps. Send the letter to the applicant or the other body separately.</p>
            <Table caption="Terms of a return and of forwarding" columns={["What happened", "What to press", "Term from the receipt"]}>
                <tr>
                    <th scope="row">The appeal is drawn up wrongly</th>
                    <td>
                        <Ui>Return to the applicant</Ui>
                    </td>
                    <td>10 days</td>
                </tr>
                <tr>
                    <th scope="row">Data for a decision are missing</th>
                    <td>
                        <Ui>Return to the applicant</Ui>
                    </td>
                    <td>5 days</td>
                </tr>
                <tr>
                    <th scope="row">The matter of the appeal belongs to another body</th>
                    <td>
                        <Ui>Forward to the proper body</Ui>
                    </td>
                    <td>5 days</td>
                </tr>
                <tr>
                    <th scope="row">Another body holds the requested information</th>
                    <td>
                        <Ui>Forward to the proper body</Ui>
                    </td>
                    <td>The cabinet reminds you of 5 working days. Tell the applicant the same day.</td>
                </tr>
            </Table>
            <p>
                If the letter isn't ready yet, press <Ui>Mark for return</Ui>. The cabinet reminds you of the term. You can record a step
                after its term too, but the card shows that it was late. Information requests are never returned.
            </p>

            <h2>Leave it without consideration</h2>
            <p>
                Press <Ui>Don't consider the appeal</Ui>, enter who decided it and when the applicant was told. This doesn't apply to
                information requests. There are two reasons:
            </p>
            <ul>
                <li>The appeal is a repeat one, and the previous one from the same applicant was closed with an answer.</li>
                <li>The complaint came too late. If there was a good reason, the law allows the term to be renewed.</li>
            </ul>

            <h2>Avoid the typical mistakes</h2>
            <ul>
                <li>Don't forget to tell the applicant of an extension. It isn't automatic.</li>
                <li>Answer the question itself. Don't just point the applicant to a website.</li>
                <li>
                    Choose the kind by what the letter says, not by its title. A request may be called an appeal and the other way round.
                </li>
                <li>Count the deadline from the day of receipt, not from the day of sending or registration.</li>
                <li>Comply with the demands of the Parliament Commissioner for Human Rights.</li>
            </ul>
            <p>
                The cabinet doesn't handle requests of deputies and advocates in this section. They have deadlines of their own, so keep
                track of them separately.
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
            <p>While a legal hold covers a document of the appeal or its case, the applicant's data isn't erased.</p>

            <h2>Make a report</h2>
            <p>
                Press <Ui>Report</Ui>, choose a period and save the table with <Ui>Export</Ui>. It doesn't replace the state statistical
                form.
            </p>

            <Related topics={["admin-appeals", "documents-registration", "notifications-kinds"]} />
        </>
    );
}
