import { Figure, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-reject" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Decline if you find a mistake in the document or don't agree with it. The <Ui>Decline</Ui> button is there when the document
                is awaiting your signature.
            </p>
            <Steps>
                <li>
                    Open the document and click <Ui>Decline</Ui> at the top of the page.
                </li>
                <li>
                    In the <Ui>Reason</Ui> field, explain what needs to be corrected. You can't decline without a reason.
                </li>
                <li>
                    Click <Ui>Decline</Ui> in the window.
                </li>
            </Steps>
            <p>The document becomes “Declined”, and everyone who has access to it can see the reason.</p>
            <Figure
                name="documents-reject"
                alt="The “Decline to sign?” window with a field for the reason and the “Cancel” and “Decline” buttons."
            />

            <h2>What happens after you decline</h2>
            <p>One decision to decline stops the route for everyone:</p>
            <ul>
                <li>the author is notified and sees the reason at the top of the document's page;</li>
                <li>the other participants can no longer sign or approve this document;</li>
                <li>signatures that were already added stay in the document.</li>
            </ul>
            <p>
                The author can correct the document or send it again unchanged. It will then await your signature again if you're still on
                the route. Your earlier decision is kept in the “Declined earlier” card.
            </p>

            <h2>If you declined by mistake</h2>
            <p>
                You can't take this decision back. Ask the author to send the document for signing again, and sign it when you get the
                notification.
            </p>

            <Related topics={["documents-sign", "documents-decide", "documents-edit"]} />
        </>
    );
}
