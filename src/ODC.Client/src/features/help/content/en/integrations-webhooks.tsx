import { Code, Related, Steps, Table, Tip, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "integrations-webhooks" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A webhook is an address of another system which the cabinet notifies of the events of the organization's documents. The system
                then need not keep asking whether a document has been signed. The messages hold no titles or contents of documents, only the
                number, the status and identifiers.
            </p>
            <h2>Add a webhook</h2>
            <Steps>
                <li>
                    Open <Ui>Integrations</Ui> → <Ui>Webhooks</Ui> and press <Ui>Create webhook</Ui>.
                </li>
                <li>
                    Enter a name and an address. The address begins with <Code>https://</Code> and is reachable from the internet.
                </li>
                <li>Tick the events to be told of.</li>
                <li>
                    Press <Ui>Create webhook</Ui> and save the secret. It is shown only once.
                </li>
                <li>
                    Press <Ui>Test</Ui>. The event “Test” appears in the delivery log.
                </li>
            </Steps>
            <p>The cabinet signs every event with the secret. The signature lets your system make sure that the cabinet sent the event.</p>
            <h2>What the delivery log shows</h2>
            <Table caption="Delivery statuses" columns={["Status", "What it means"]}>
                <tr>
                    <th scope="row">Waiting</th>
                    <td>The event is not delivered yet. After a failure the cabinet tries again, up to 10 times in all.</td>
                </tr>
                <tr>
                    <th scope="row">Delivered</th>
                    <td>The server took the event.</td>
                </tr>
                <tr>
                    <th scope="row">Not delivered</th>
                    <td>Every attempt failed. Remove the cause and send the event again.</td>
                </tr>
            </Table>
            <h2>Why a webhook was turned off</h2>
            <p>
                The cabinet turns a webhook off when the server refuses events many times in a row or answers that the address is gone. The
                reason stands under the name of the webhook. Correct the address: press <Ui>Edit webhook</Ui> and tick <Ui>Enabled</Ui>.
            </p>
            <h2>When to replace the secret</h2>
            <p>
                Press <Ui>Replace the secret of the webhook</Ui> if a stranger may have seen it. The old secret stops working at once, so
                enter the new one in your system right away.
            </p>
            <Tip>
                Give the developer of your system the “Integrations” document supplied with the cabinet: it has examples of the events and of
                checking the signature.
            </Tip>
            <Related topics={["integrations-keys", "documents-lifecycle"]} />
        </>
    );
}
