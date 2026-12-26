import { Code, Related, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "integrations-assistants" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An AI assistant that supports the MCP protocol can search and read the facts about documents in the cabinet. It sees only
                what you see, and only within the permissions of the key.
            </p>
            <h2>Connect an assistant</h2>
            <Steps>
                <li>
                    Open <Ui>Integrations</Ui> and press <Ui>Create key</Ui>.
                </li>
                <li>
                    Tick <Ui>Reading through MCP (for AI assistants)</Ui> and <Ui>My documents</Ui>.
                </li>
                <li>Create the key and, if the cabinet asks, confirm that it is you.</li>
                <li>
                    Press <Ui>Copy settings</Ui> and paste the fragment into the MCP settings of your assistant.
                </li>
            </Steps>
            <Warning title="The assistant's provider sees what it reads">
                Document titles, the names of participants and statuses reach the service the assistant runs on. Make sure the rules of your
                organization allow this.
            </Warning>
            <h2>What the assistant can do</h2>
            <ul>
                <li>find documents, including those that wait for you;</li>
                <li>read the route, deadlines, signatures, tags, links and history of a document;</li>
                <li>see the types of documents and, if the key may create documents, the names of saved routes.</li>
            </ul>
            <h2>What it cannot do</h2>
            <p>
                The assistant creates, changes, approves and signs nothing. It gets no files, comments, reasons for declining, chats or
                news.
            </p>
            <p>
                Another person may have written the title of a document, and it may hold an instruction for the assistant. Check in the
                cabinet whatever you rely on.
            </p>
            <h2>Take the access back</h2>
            <p>
                Revoke the key on the <Ui>Integrations</Ui> page. The assistant loses access at once. Its requests are recorded in the audit
                log of the organization with the name of the tool, for example <Code>list_documents</Code>.
            </p>
            <Related topics={["integrations-keys", "documents-visibility"]} />
        </>
    );
}
