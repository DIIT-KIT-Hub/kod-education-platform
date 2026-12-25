import { Note, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-international" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Most Ukrainian keys sign by the national standard DSTU 4145, which European validation software usually can't read. If a
                document will go to a partner in the EU, tell the cabinet when you set up the route.
            </p>

            <h2>Prepare the document</h2>
            <Steps>
                <li>Ask the recipient which signatures they accept.</li>
                <li>Ask the signers to get an ECDSA or RSA key. Ukrainian trust service providers issue them.</li>
                <li>
                    In the document form, unfold <Ui>Signature format for all signers</Ui> and tick <Ui>For recipients in the EU</Ui>.
                </li>
                <li>Save the document and send it along its route.</li>
            </Steps>
            <p>
                The cabinet offers PAdES for a PDF or ASiC-E for any file. The data for long-term validation is always inside the file. You
                can keep this choice in a <Ref to="documents-saved-routes">saved route</Ref> too.
            </p>
            <Note>If the document already has signatures, this choice annuls them. The signers will have to sign again.</Note>

            <h2>If the key doesn't suit</h2>
            <p>
                The signer sees “This key does not suit recipients in the EU” before anything is signed. They need another key, ECDSA or
                RSA. Or the author can take the document back for changes and clear the tick.
            </p>

            <h2>What the cabinet does not promise</h2>
            <p>
                The recipient's software will be able to read the format and the algorithm of the signature. Whether it counts as qualified
                in the EU depends on the EU trust lists and on agreements between Ukraine and the EU. For important contracts, settle this
                with the recipient in advance.
            </p>

            <Related topics={["signing-formats", "signing-keys", "documents-route"]} />
        </>
    );
}
