import documentsRejectImage from "@/features/help/images/en/documents-reject.webp";
import { Figure, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-reject" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                If the document contains a mistake or you disagree with it, decline to sign — the author will see the reason, correct the
                document and can send it again.
            </p>
            <Figure
                src={documentsRejectImage}
                alt="The decline window"
                caption="Declining: give the reason; the author sees it on the document card."
            />
            <Steps>
                <li>
                    Open the document and click <Ui>Decline</Ui>.
                </li>
                <li>
                    In the “Decline to sign?” window, enter the <Ui>Reason</Ui> (required, up to 1000 characters) — specifically what needs
                    to be fixed.
                </li>
                <li>
                    Click <Ui>Decline</Ui>. “Document rejected” appears.
                </li>
            </Steps>
            <p>
                The very first decline stops the route: the document gets the “Rejected” status, and the other signers can no longer sign
                it. Your name and the reason are shown at the top of the document card. The author will correct the document and send it
                again — then it will reappear in your queue.
            </p>
        </>
    );
}
