import { Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-external" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A document can be signed by a person who has no account: a client, a partner or a representative of another organization.
                All they need is an e-mail address and a qualified electronic signature key.
            </p>

            <h2>Invite a person</h2>
            <Steps>
                <li>
                    In the “Document route” card, click <Ui>Invite an external signer</Ui>.
                </li>
                <li>Enter the full name and the e-mail address. Check the address: the code will be sent there.</li>
                <li>
                    Enter the person's taxpayer number, the EDRPOU code of their organization, or both. The cabinet recognizes the key by
                    them.
                </li>
                <li>
                    Click <Ui>Add to the route</Ui> and send the document as usual.
                </li>
            </Steps>
            <p>
                With the EDRPOU code alone, anybody with a key of that organization can sign. Add the taxpayer number if exactly this person
                must sign.
            </p>
            <p>
                Without an account a person can only sign, not approve or acknowledge. One document can have up to 10 such people. A saved
                route doesn't keep them, and a document with annexes can't be sent to them.
            </p>

            <h2>What the person sees</h2>
            <p>
                When their turn comes, the cabinet sends an e-mail with a code. The e-mail names you, the organization and the number of the
                document, but not its title, and the file isn't attached. The person opens the signing page, enters the code and signs a
                short statement with their key. Only then do they see the document and can sign it or decline.
            </p>

            <h2>Follow the invitation</h2>
            <p>
                The document page shows the status of the invitation and how long it is valid beside the person's name. There the author can{" "}
                <Ui>Send again</Ui> or <Ui>Revoke the invitation</Ui>.
            </p>
            <ul>
                <li>A new e-mail has a new code, and the previous code stops working. Up to three e-mails can be sent in a day.</li>
                <li>After you revoke an invitation its code opens nothing, and the route still waits for this person.</li>
                <li>If the invitation has expired, send it again.</li>
            </ul>
            <p>
                An e-mail reminds the person of the deadline of the stage, at most once a day. It has neither a code nor a link: the person
                goes back to the invitation they already have.
            </p>

            <Related topics={["documents-route", "documents-deadlines", "documents-saved-routes"]} />
        </>
    );
}
