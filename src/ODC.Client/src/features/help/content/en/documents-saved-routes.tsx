import savedRoutesImage from "@/features/help/images/en/documents-saved-routes.webp";
import { Figure, Note, Ref, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-saved-routes" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                If the same people often sign your documents, save them as a route. It remembers the signers, their order and the signature
                format, and you choose all of it with one click.
            </p>
            <Table>
                <thead>
                    <tr>
                        <th>Route</th>
                        <th>Who uses it</th>
                        <th>Who creates and changes it</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>Base</td>
                        <td>Everyone who creates documents in the organization</td>
                        <td>Users with the “Base routes of the organization” permission</td>
                    </tr>
                    <tr>
                        <td>Your own</td>
                        <td>Only you</td>
                        <td>Only you</td>
                    </tr>
                </tbody>
            </Table>
            <h2>Choose a route in a document</h2>
            <Steps>
                <li>
                    In a new document the saved routes are at the top of the <Ui>Signing route</Ui> card: the base routes of the
                    organization first, then yours. With more than four, the <Ui>All</Ui> button with their number opens the rest.
                </li>
                <li>Click a route — its signers appear in the document. Change them as usual if you need to.</li>
                <li>
                    If you chose the wrong route, click <Ui>Undo choice</Ui>: what was there before comes back.
                </li>
            </Steps>
            <p>
                When the document already has signers, click <Ui>Choose a saved route</Ui> under the list: the new route replaces them. A
                route does not change the format of a document that already has signatures.
            </p>
            <Note>
                Someone who cannot sign documents now (blocked or no longer working in the organization) is not added; the cabinet names
                them next to the route.
            </Note>
            <h2>Save a route</h2>
            <Steps>
                <li>
                    Add the signers in a document and click <Ui>Save as a route</Ui>. Or open <Ui>Saved routes</Ui> on the documents page
                    and click <Ui>New route</Ui>.
                </li>
                <li>
                    Enter the <Ui>Route name</Ui>, for example “HR orders”.
                </li>
            </Steps>
            <h2>Base routes of the organization</h2>
            <p>
                These are ready-made options for typical documents: nobody has to remember who signs and in which order. They are added by
                users with the “Base routes of the organization” permission, usually the head of the organization, the records clerk and the
                system administrator.
            </p>
            <Steps>
                <li>
                    On the <Ui>Saved routes</Ui> page open the <Ui>Base</Ui> tab, click <Ui>New base route</Ui>, add the signers and a name,
                    and save.
                </li>
                <li>
                    A route of your own can become a base one too: edit it and choose <Ui>Base</Ui> under <Ui>Whom the route is for</Ui>.
                </li>
            </Steps>
            <p>
                Without this permission you can choose a base route in a document, or click <Ui>Make a copy</Ui> and change the copy to suit
                you.
            </p>
            <h2>Change or delete</h2>
            <p>
                The <Ui>Saved routes</Ui> page draws every route as a line: photos joined by a line sign one after another, separate ones in
                any order. From here you can create a document, edit a route, copy it or delete it. If you change the chosen route right in
                a document, <Ui>Update route</Ui> appears next to its name.
            </p>
            <Figure
                src={savedRoutesImage}
                alt="The page of the saved routes"
                caption="The base routes of the organization; your own are on the “Mine” tab."
            />
            <p>
                Documents already created do not change: each has a <Ref to="documents-route">signing route</Ref> of its own.
            </p>
            <p>Everyone can have up to 50 routes of their own, an organization up to 100 base ones.</p>
        </>
    );
}
