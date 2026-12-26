import { Figure, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "structure-view" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open <Ui>Structure</Ui> in the menu. The tree shows the current organization: its units and nested organizations.
            </p>
            <p>
                The first levels are open right away, and deeper branches are folded. The number next to a name shows how many employees the
                unit has.
            </p>
            <Figure
                name="structure"
                alt="The structure tree: the organization at the top, its units below with their types and numbers of employees"
                caption="You can unfold or fold a branch, and a name leads to the unit's page."
            />
            <h2>How to find a unit</h2>
            <Steps>
                <li>
                    In the search box, type the unit's name, abbreviation or code, whatever you remember. The tree keeps the matches and the
                    branches that lead to them.
                </li>
                <li>Click the name of the unit. Its page opens with the employees.</li>
            </Steps>
            <p>A unit you find is shown with everything nested in it. To see the whole tree again, clear the box.</p>
            <h2>If a unit isn't in the tree</h2>
            <p>Check two reasons:</p>
            <ul>
                <li>
                    The unit belongs to another organization. Go there with the switcher at the top of the page:{" "}
                    <Ref to="intro-organizations" />.
                </li>
                <li>The unit is inactive. Only people who manage the structure can see it.</li>
            </ul>
            <Related topics={["structure-unit", "structure-organizations", "documents-visibility"]} />
        </>
    );
}
