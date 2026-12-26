import { Note, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-appeals" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Fill in two lists before you start working with citizens' appeals. Topics are needed for the report, and non-working days
                for the deadlines of information requests.
            </p>

            <h2>Add the topics</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Topics of appeals</Ui> and press <Ui>New topic</Ui>.
                </li>
                <li>Enter the name and the order in the list.</li>
                <li>
                    Press <Ui>Save the topic</Ui>.
                </li>
            </Steps>
            <p>
                A topic that appeals already have can't be deleted. Untick <Ui>Active</Ui> in it, and it will no longer be offered.
            </p>

            <h2>Fill in the non-working days</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Non-working days</Ui> and press <Ui>Add a day</Ui>.
                </li>
                <li>Choose the day and write why it is non-working.</li>
                <li>
                    Press <Ui>Save non-working day</Ui>.
                </li>
            </Steps>
            <p>The cabinet already treats Saturdays and Sundays as non-working days. Add the holidays at the start of every year.</p>
            <Note>A change of the calendar doesn't move the deadlines already set.</Note>

            <h2>Give access</h2>
            <p>
                The “Citizens' appeals” permission lets a person register and close appeals. “View citizens' appeals” opens the list and the
                report. Both work in the unit of the position and the units under it. The assignee of an appeal doesn't need them.
            </p>

            <Related topics={["documents-appeals", "roles-permissions"]} />
        </>
    );
}
