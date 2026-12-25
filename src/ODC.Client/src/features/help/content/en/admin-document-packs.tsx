import { Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-document-packs" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A pack adds related document types to the organization in one go, with their fields, numbering and descriptions. There are
                two packs: <Ui>Personnel documents</Ui> and <Ui>Education</Ui>.
            </p>
            <Note>
                The packs are not state forms. They are a convenient start: check the fields and numbers and change them to what is
                customary in your organization.
            </Note>

            <h2>Add a pack</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Document types</Ui> and click <Ui>Ready-made packs</Ui>.
                </li>
                <li>Preview the pack you need: each type shows an example of its number and its fields.</li>
                <li>Clear the marks of what you don't need.</li>
                <li>
                    Click <Ui>Add selected</Ui>.
                </li>
            </Steps>
            <p>
                From then on these are ordinary document types of your organization: you can{" "}
                <Ref to="admin-document-types">change them</Ref>, make them inactive or delete them. Their names and fields are stored in
                Ukrainian.
            </p>

            <h2>Why something is not added</h2>
            <Table caption="Marks in a pack" columns={["Mark", "What it means"]}>
                <tr>
                    <th scope="row">Already there</th>
                    <td>The type was added before. Your changes to it stay.</td>
                </tr>
                <tr>
                    <th scope="row">A type with this name exists</th>
                    <td>Rename your own type if you need both.</td>
                </tr>
                <tr>
                    <th scope="row">The same numbers</th>
                    <td>The number template matches another type's. Change it there.</td>
                </tr>
                <tr>
                    <th scope="row">Deleted earlier</th>
                    <td>The type comes back only if you mark it yourself.</td>
                </tr>
            </Table>
            <p>An organization can have up to 100 document types. If a pack doesn't fit, mark fewer types.</p>

            <h2>The route of a pack</h2>
            <p>
                A pack can create a base route that orders will start with. Its steps go to positions, so it appears only when somebody
                holds those positions and you may manage base routes. Otherwise <Ref to="documents-saved-routes">create a route</Ref>{" "}
                yourself and choose it in the document type.
            </p>

            <h2>If a pack doesn't suit you</h2>
            <p>Adding a pack can't be undone in one step. Delete the types no document has and make the others inactive.</p>

            <Related topics={["admin-document-types", "documents-saved-routes", "documents-fields"]} />
        </>
    );
}
