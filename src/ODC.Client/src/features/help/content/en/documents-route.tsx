import { Code, Ref, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-route" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <Steps>
                <li>
                    Choose the signing order: <Ui>Sequential</Ui> (one after another, the default) or <Ui>Parallel</Ui> (in any order).
                </li>
                <li>
                    In the <Ui>Find an employee</Ui> box, start typing a last name, first name or email (at least 2 characters). Up to 10
                    active employees with their primary positions appear.
                </li>
                <li>Click an employee — they are added to the end of the route with a sequence number.</li>
                <li>
                    Change the order with the <Ui>Up</Ui> and <Ui>Down</Ui> buttons, remove signers with <Ui>Remove</Ui>.
                </li>
            </Steps>
            <ul>
                <li>
                    <strong>Sequential:</strong> only the first signer in line who hasn't signed yet can sign. The next one sees the
                    document under “Awaiting my signature” after the previous signer has signed. Suitable for bottom-up approval (specialist
                    → head of division → director of department → head of organization).
                </li>
                <li>
                    <strong>Parallel:</strong> all signers can sign at the same time in any order. Suitable for documents signed by a
                    committee.
                </li>
                <li>A maximum of 50 signers, each person only once.</li>
                <li>A document without signers can only be saved as a draft.</li>
            </ul>
            <h2>Signature</h2>
            <p>
                In the <Ui>Signature</Ui> card you choose how every participant of the route signs: the format (
                <Ui>Choose the format to sign the document in</Ui>), the <Ui>Signature type</Ui> (for CAdES{" "}
                <Ui>Signature and data in separate files (detached)</Ui> or <Ui>Signature and data in one file (enveloped)</Ui>; for ASIC-E
                the signature in the container, <Ui>CAdES</Ui> or <Ui>XAdES</Ui>) and the <Ui>Signature format</Ui>
                (for CAdES “CAdES-X Long – Long-term with full CA data for verification” at first, for PAdES and XAdES in a container B-LT).
                Signers do not choose the format themselves: each adds their signature to the previous signer's file, so at the end of the
                route one file holds the document with everyone's signatures. The route does not set the <Ui>Signature algorithm</Ui>: every
                signer chooses it when signing. What each option means — see “<Ref to="signing-formats">Signature formats and levels</Ref>”.
            </p>
            <ul>
                <li>
                    <strong>PAdES</strong> — a signed PDF with the signatures embedded in the document itself (PDF only; the default for a
                    PDF).
                </li>
                <li>
                    <strong>CAdES</strong> — a <Code>.p7s</Code> signature file for any document (enveloped — the document inside the
                    signature).
                </li>
                <li>
                    <strong>ASIC-E</strong> — a container (archive) holding the document and every signature (CAdES or XAdES).
                </li>
            </ul>
            <p>
                XAdES and ASIC-S are not offered for a new route: no next signature can be added to them, so the participants' signatures
                are independent and do not come together in one file. A route set to XAdES or ASIC-S earlier keeps its format: every
                participant signs the document separately, and the card keeps each one's signature file. XAdES with the type{" "}
                <Ui>Signature and data in one file (enveloped)</Ui> places the signature inside the document itself, so it needs an XML
                document: for another file an explanation appears under the <Ui>Signature type</Ui> field, and the document cannot be saved
                until you choose another type or format. Changing the format or type of a document that already has signatures (for a
                container, CAdES to XAdES or back) annuls them (they stay on the card), and every participant signs again; another signature
                format of the same type keeps the existing signatures.
            </p>
        </>
    );
}
