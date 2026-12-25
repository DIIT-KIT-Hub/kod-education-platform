import { Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-addressees" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>Address a stage to a position or a group when it matters that the step is done, not who exactly does it.</p>

            <h2>Add a position or a group</h2>
            <Steps>
                <li>
                    In the “Document route” card, choose <Ui>A position or a group</Ui>.
                </li>
                <li>Enter the name of a position, a unit or a group.</li>
                <li>Click the one you need among the results.</li>
            </Steps>
            <p>A position nobody holds isn't in the search. A saved route remembers the position or the group, not the people.</p>

            <h2>Who will act</h2>
            <p>
                The cabinet finds the people when the document reaches the stage. Everyone who holds the position or belongs to the group gets
                it. As soon as one of them completes the step, the others no longer need to.
            </p>
            <p>
                If there's nobody to complete the step, the stage waits. The author and those who manage documents are notified. The stage goes
                on once somebody is given the position or people are added to the group.
            </p>

            <h2>Create a group</h2>
            <p>Groups are kept by people with the “Organization's base routes” permission.</p>
            <Steps>
                <li>
                    On the “Saved routes” page, click <Ui>Groups</Ui>, then <Ui>New group</Ui>.
                </li>
                <li>Enter a name, for example “Accounting”, and add people.</li>
                <li>
                    Click <Ui>Save group</Ui>.
                </li>
            </Steps>
            <p>A group can have up to 50 people, and an organization up to 100 groups.</p>

            <Related topics={["documents-route", "documents-saved-routes", "profile-absence"]} />
        </>
    );
}
