import { Ref, Related, Table } from "@/features/help/components/Manual";

/**
 * The manual page "structure-organizations" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Every top-level organization works on its own. Its documents never mix with those of the others, even if a person works in
                several organizations.
            </p>
            <h2>Shared and separate</h2>
            <Table caption="Which data the whole cabinet shares and which is separate" columns={["Data", "Who it belongs to"]}>
                <tr>
                    <th scope="row">Documents, chats, notifications</th>
                    <td>Separate in every organization.</td>
                </tr>
                <tr>
                    <th scope="row">Structure, positions, audit log</th>
                    <td>Separate. The organization's administrator maintains the structure and positions.</td>
                </tr>
                <tr>
                    <th scope="row">Account</th>
                    <td>One for the whole cabinet, with the same email, password and photo.</td>
                </tr>
                <tr>
                    <th scope="row">News</th>
                    <td>Shared. Every user of the cabinet reads it.</td>
                </tr>
                <tr>
                    <th scope="row">Support requests</th>
                    <td>Shared. The support team of the whole cabinet handles them.</td>
                </tr>
                <tr>
                    <th scope="row">Roles and unit types</th>
                    <td>Shared. Organizations choose them from one list.</td>
                </tr>
            </Table>
            <h2>Nested organizations</h2>
            <p>
                One organization can be part of another, such as a subsidiary in a group of companies. Its data is kept together with the
                data of the main organization. That's why the switcher doesn't list it: look for it in the structure tree.
            </p>
            <p>On the page of every unit, the “Organization: …” label shows which organization it belongs to.</p>
            <h2>Where your permissions apply</h2>
            <p>
                A permission applies in the organization of the position whose role grants it. For example, the “Organization documents”
                permission opens the documents of that organization, not of every organization in the cabinet.
            </p>
            <p>
                How to go to another organization of yours: <Ref to="intro-organizations" />.
            </p>
            <Related topics={["structure-view", "documents-visibility", "admin-scope"]} />
        </>
    );
}
