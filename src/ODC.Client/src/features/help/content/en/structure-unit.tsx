import { Figure, Ref, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "structure-unit" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                To open the page, click the name of a unit in the structure tree. For your own unit, the “Positions” card in your profile is
                quicker.
            </p>
            <p>The top shows the unit's type, code and organization. Below are the cards of nested units and the list of employees.</p>
            <Figure
                name="structure-unit"
                alt="A unit page: the name with the code at the top, cards of nested units and the table of employees"
                caption="The head of the unit comes first in the list."
            />
            <h2>Who is on the list</h2>
            <p>
                Heads with the “Head” mark come first, then the other employees by last name. A person with two positions in the unit has
                two rows. The “(secondary position)” label marks a position that isn't the primary one. Blocked employees aren't listed.
            </p>
            <p>
                To find a person, type their last or first name in the <Ui>Search employees</Ui> box.
            </p>
            <h2>How to contact an employee</h2>
            <p>In the employee's row, choose what suits you:</p>
            <ul>
                <li>Click the address to write an email.</li>
                <li>Click the phone number to call.</li>
                <li>
                    Click <Ui>Message</Ui> to open a one-to-one chat. You see the button if you have access to chats.
                </li>
            </ul>
            <h2>How to change a unit</h2>
            <p>
                The <Ui>Add unit</Ui> and <Ui>Edit</Ui> buttons are visible to people who manage the organization's structure. Employees are
                added in the person's account, not here: <Ref to="admin-users-edit" />.
            </p>
            <Related topics={["structure-view", "chats-start", "structure-manage"]} />
        </>
    );
}
