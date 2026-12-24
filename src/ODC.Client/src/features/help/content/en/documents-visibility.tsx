import { Related, Table } from "@/features/help/components/Manual";

/**
 * The manual page "documents-visibility" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You always see documents you created and documents sent to you along a route. Whether you see others depends on the
                permissions of your position.
            </p>
            <Table caption="Permissions to view documents" columns={["Permission", "Documents it opens", "Who usually has it"]}>
                <tr>
                    <th scope="row">Unit documents</th>
                    <td>Documents of the unit you work in and of all units within it.</td>
                    <td>The head of a unit and their deputy</td>
                </tr>
                <tr>
                    <th scope="row">Organization documents</th>
                    <td>Documents of the whole organization where you hold a position, with all its units.</td>
                    <td>The head of the organization, their deputy and records clerks</td>
                </tr>
                <tr>
                    <th scope="row">All documents</th>
                    <td>All documents of the current top-level organization and the organizations within it.</td>
                    <td>System administrators</td>
                </tr>
            </Table>
            <p>
                If you hold several positions, each permission works only where the position grants it. Suppose you head one organization
                and are a regular employee of another. In the second one, you see only your own documents and those sent to you along a
                route.
            </p>

            <h2>Who will see your document</h2>
            <p>It depends on the route and on the “Unit” field:</p>
            <ul>
                <li>every participant of the route, those of later stages too — from the moment you send the document;</li>
                <li>heads of the chosen unit and of the units it belongs to;</li>
                <li>the management of the organization and records clerks;</li>
                <li>system administrators.</li>
            </ul>
            <p>
                Heads and records clerks can see the document while it's still a draft. If you withdraw the document, the participants no
                longer see it.
            </p>

            <h2>Participants from other organizations</h2>
            <p>
                A person from another organization sees only the documents sent to them along a route in yours. Your other documents, even
                those of the same unit, stay closed to them.
            </p>

            <h2>If you can't see a document</h2>
            <p>
                A document you have no access to isn't in the list, and a direct link to it shows “Document not found”. Ask the author to
                send you the file, or contact the administrator if you need access for your work.
            </p>

            <Related topics={["documents-list", "intro-access", "roles-permissions"]} />
        </>
    );
}
