import { Code, Figure, Related, Steps, Table } from "@/features/help/components/Manual";

/**
 * The manual page "intro-organizations" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>You have one account but may work in several organizations. Each has its own documents, chats, structure and permissions.</p>
            <h2>How to switch to another organization</h2>
            <p>
                The name of the current organization is at the top of every page. If several organizations are open to you, there is a list
                in its place.
            </p>
            <Steps>
                <li>Open the list with the name of the organization at the top of the page.</li>
                <li>Choose the organization you need. The cabinet opens its home page.</li>
            </Steps>
            <Figure
                name="organization-bar"
                alt="The line at the top of a page: the name of the current organization and the list for choosing another one"
            />
            <p>
                The address of a page may contain the code of an organization, for example <Code>/o/FUND/documents</Code>. Such a link opens
                the section of that very organization. An address without a code opens your main organization.
            </p>
            <h2>What you can do in an organization</h2>
            <p>It depends on the label next to the name of the organization:</p>
            <Table caption="How you work in an organization" columns={["Label", "Why it's there", "What is open to you"]}>
                <tr>
                    <th scope="row">No label</th>
                    <td>You hold a position in this organization.</td>
                    <td>Everything your positions in it allow.</td>
                </tr>
                <tr>
                    <th scope="row">Guest</th>
                    <td>You were added as a signer of a document or a member of a chat.</td>
                    <td>Only the documents sent to you for signing and the chats you were added to.</td>
                </tr>
                <tr>
                    <th scope="row">Administrator of all organizations</th>
                    <td>You administer the whole cabinet but hold no position in this organization.</td>
                    <td>All sections. Your actions are recorded in the audit log of the organization and in that of the platform.</td>
                </tr>
            </Table>
            <h2>What is gathered from all organizations</h2>
            <p>You don't need to switch to see:</p>
            <ul>
                <li>the documents waiting for your signature and the figures on the home page;</li>
                <li>notifications;</li>
                <li>the list of your chats.</li>
            </ul>
            <p>
                An item from another organization carries its name. Click the item, and the cabinet takes you to that organization. News is
                shared by the whole cabinet and is the same everywhere.
            </p>
            <h2>How to involve someone from another organization</h2>
            <p>
                A person from another organization can sign a document or join a chat. Enter their full email address in the search: the
                cabinet won't find them by name or by a part of the address.
            </p>
            <p>In your organization this person works as a guest. A guest can't invite anyone else.</p>
            <Related topics={["documents-route", "chats-start", "structure-organizations"]} />
        </>
    );
}
