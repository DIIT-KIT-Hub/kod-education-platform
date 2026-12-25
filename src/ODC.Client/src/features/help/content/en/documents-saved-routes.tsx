import { Figure, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-saved-routes" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Save a route if your documents regularly go through the same people. It remembers the stages, the participants, their roles
                and, if needed, the signature format.
            </p>

            <h2>Choose a route for a document</h2>
            <Steps>
                <li>
                    Open the form of a new document, or click <Ui>Edit</Ui> in a draft.
                </li>
                <li>
                    In the “Document route” card, click the route you need. If you don't see it, click <Ui>All</Ui> first.
                </li>
                <li>Check the stages and participants and change them if needed.</li>
            </Steps>
            <p>
                If the document already has participants, click <Ui>Choose a saved route</Ui>. The new route replaces them. To bring the
                former route back, click <Ui>Undo choice</Ui>.
            </p>
            <p>The cabinet doesn't add people who can't take their role now. It names them in the “Not everyone was added” message.</p>

            <h2>Save a route from a document</h2>
            <Steps>
                <li>Add participants to the document and arrange them in stages.</li>
                <li>
                    Click <Ui>Save as a route</Ui>.
                </li>
                <li>Enter a name you'll recognize, for example “HR orders”.</li>
                <li>
                    Click <Ui>Save route</Ui>.
                </li>
            </Steps>
            <p>
                If there's already a route with this name, the button says <Ui>Replace route</Ui>.
            </p>

            <h2>Base routes and your own</h2>
            <p>Base routes are shared by the organization, while only you see your own.</p>
            <Table
                caption="Differences between base routes and your own"
                columns={["Route", "Who uses it", "Who changes it", "How many there can be"]}
            >
                <tr>
                    <th scope="row">Base</th>
                    <td>Everyone who creates documents in the organization.</td>
                    <td>
                        People with the “Organization's base routes” permission. Usually the head of the organization, records clerks and
                        system administrators.
                    </td>
                    <td>Up to 100 per organization</td>
                </tr>
                <tr>
                    <th scope="row">Your own</th>
                    <td>Only you.</td>
                    <td>Only you.</td>
                    <td>Up to 50</td>
                </tr>
            </Table>
            <p>
                If you have this permission, choose whom the route is for when you save it: <Ui>For myself</Ui> or <Ui>Base</Ui>.
            </p>

            <h2>Conditional stages</h2>
            <p>
                A stage of a base route can be for some documents only. For example, the financial director also approves invoices above UAH
                100,000.
            </p>
            <Steps>
                <li>
                    Open the base route and choose the type you need in <Ui>Document type of the route</Ui>.
                </li>
                <li>
                    Under the stage, click <Ui>Add a condition to stage</Ui>.
                </li>
                <li>Choose what the stage depends on, the comparison and the value.</li>
                <li>
                    Click <Ui>Save route</Ui>.
                </li>
            </Steps>
            <p>
                A stage can depend on the unit, the document type or its own fields: numbers, lists and checkboxes. For contracts, there is
                also the amount in hryvnias. A stage has at most three conditions, and the document must meet them all.
            </p>
            <p>
                The document form shows whether the stage will be on the route. To keep it there whatever the data, click{" "}
                <Ui>Always include</Ui>. Before you send the document, the cabinet names the stages it will skip.
            </p>
            <p>
                The cabinet makes the final check when the document is sent. The document's card and history show the skipped stages and the
                reasons. If the contract amount is missing or in another currency, the stage stays.
            </p>

            <h2>Change or delete a route</h2>
            <p>
                On the “Documents” page, click <Ui>Saved routes</Ui>. Each route has these actions:
            </p>
            <ul>
                <li>
                    <Ui>Create document</Ui> — start a new document with this route;
                </li>
                <li>
                    <Ui>Edit</Ui> — change the name, participants, stages or format;
                </li>
                <li>
                    <Ui>Make a copy</Ui> — create a new route based on this one;
                </li>
                <li>
                    <Ui>Delete</Ui> — remove the route from the list.
                </li>
            </ul>
            <Figure
                name="documents-saved-routes"
                alt="The page of saved routes: tabs for base routes and your own, a search field, and routes with their stages."
                caption="The tabs separate the organization's base routes from your own."
            />
            <p>
                Changes to a route don't affect documents that already exist. If a base route doesn't suit you and you can't change it, make
                a copy.
            </p>

            <Related topics={["documents-route", "documents-create", "signing-formats"]} />
        </>
    );
}
