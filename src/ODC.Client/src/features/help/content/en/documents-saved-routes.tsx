import savedRoutesImage from "@/features/help/images/en/documents-saved-routes.webp";
import { Figure, Note, Ref, Steps, Ui } from "@/features/help/components/Manual";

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
            <h2>Choose a route in a document</h2>
            <Steps>
                <li>
                    In a new document the saved routes are at the top of the <Ui>Signing route</Ui> card: yours first, then the shared ones.
                    With more than three, the <Ui>All</Ui> button with their number opens the rest.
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
                <li>
                    If you manage the organization's documents (the “Manage documents” permission), choose <Ui>Who sees the route</Ui>:{" "}
                    <Ui>Only me</Ui> or <Ui>The whole organization</Ui>. Everyone who creates documents sees a shared route; only those who
                    manage the organization's documents change and delete it.
                </li>
            </Steps>
            <h2>Change or delete</h2>
            <p>
                The <Ui>Saved routes</Ui> page draws every route as a line: photos joined by a line sign one after another, separate ones in
                any order. From here you can create a document, edit a route, copy it or delete it. If you change the chosen route right in
                a document, <Ui>Update route</Ui> appears next to its name.
            </p>
            <Figure
                src={savedRoutesImage}
                alt="The page of the saved routes"
                caption="Saved routes: a sequential one, a parallel one and one shared in the organization."
            />
            <p>
                Documents already created do not change: each has a <Ref to="documents-route">signing route</Ref> of its own.
            </p>
            <p>Everyone can have up to 50 routes of their own, an organization up to 100 shared ones.</p>
        </>
    );
}
