import signingVerifyImage from "@/features/help/images/en/signing-verify.webp";
import { Code, Figure, Ref, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-verify" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <Steps>
                <li>
                    Open <Ui>Signing</Ui> → the <Ui>Verify</Ui> tab.
                </li>
                <li>
                    Drag in the signed file (<Code>*.p7s</Code>, <Code>*.pdf</Code>, <Code>*.xml</Code>, <Code>*.asics</Code>,{" "}
                    <Code>*.asice</Code>). For a detached signature, also add the original file.
                </li>
                <li>
                    Click <Ui>Verify</Ui>.
                </li>
                <li>
                    If the signatures are valid, “Signatures are valid” appears with the format, container name and number of signatures,
                    and below it the details of every signature (see below).
                </li>
                <li>
                    To keep the result of the check, click the button{" "}
                    <Ui>Report on the creation and verification of a qualified and advanced electronic signature of …</Ui> — the PDF file{" "}
                    <Code>&lt;file name&gt;_Validation_Report.pdf</Code> is downloaded.
                </li>
                <li>
                    If the signature contains the data inside, the <Ui>Download …</Ui> button lets you save the original document.
                </li>
                <li>If verification fails, “Verification failed” appears with an explanation of the reason.</li>
                <li>
                    If the browser could not read the PDF's structure (the file is encrypted, damaged or too complex), the warning “The
                    PDF's structure could not be checked” appears instead of “Signatures are valid”: do not take such signatures as valid.
                </li>
            </Steps>
            <Figure
                src={signingVerifyImage}
                alt="Checking a signature"
                caption="Checking a signature: add a signed file to see who signed it and when."
            />
            <p>Verification takes place in your browser — the file is not sent to the server.</p>
            <h2>Signature details</h2>
            <p>
                For every signature in the file the same details as in Diia are shown. Rows the signature holds nothing about are left out.
                The same details also appear right after signing — a document or files.
            </p>
            <Table>
                <thead>
                    <tr>
                        <th>Row</th>
                        <th>What it means</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>
                            <Ui>Signer</Ui> / <Ui>Electronic seal</Ui>
                        </td>
                        <td>
                            Whose signature it is (the name from the certificate). “Electronic seal” is a signature with the key of an
                            organization rather than a person. Several signatures are numbered: “Signer - 1”, “Signer - 2”…
                        </td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>Full name</Ui>, <Ui>Country</Ui>, <Ui>Taxpayer ID</Ui>, <Ui>Organization (institution)</Ui>,{" "}
                            <Ui>EDRPOU code</Ui>, <Ui>Position</Ui>
                        </td>
                        <td>The key owner's data written in the certificate.</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>Signing time</Ui>
                        </td>
                        <td>
                            When the signature was made and what attests it (in brackets). Most reliable: “confirmed by a qualified
                            signature time-stamp of the provider” or “…content time-stamp of the provider”: the provider attested the time.
                            Shown in red: a time only the signer's computer stated (“not confirmed by a qualified signature time-stamp…”, as
                            in the basic signature formats) or the document itself (“stated in the document…”), and <Ui>None</Ui> when the
                            signature holds no time.
                        </td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>Certificate issued by</Ui>, <Ui>Serial number</Ui>
                        </td>
                        <td>The provider that issued the key certificate, and the certificate's number.</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>Signature algorithm</Ui>
                        </td>
                        <td>The key type: DSTU 4145, ECDSA or RSA.</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>Signature type</Ui>
                        </td>
                        <td>
                            <Ui>Qualified</Ui> — the certificate is qualified and the key is kept on a qualified signature creation device;
                            otherwise <Ui>Advanced</Ui>.
                        </td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>Container type</Ui>, <Ui>Signature format</Ui>
                        </td>
                        <td>
                            How the signature is kept with the data (for example “Signature and data in an archive (extended) (ASiC-E)”) and
                            its level (see “<Ref to="signing-formats">Signature formats and levels</Ref>”).
                        </td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>Certificate</Ui>
                        </td>
                        <td>
                            <Ui>Qualified</Ui> or <Ui>Advanced</Ui> (in red): whether the certificate was issued as a qualified one.
                        </td>
                    </tr>
                </tbody>
            </Table>
            <h2>Verification report</h2>
            <p>
                The report is a PDF file your browser writes: the date and time, the name and size of the signature file, the files checked,
                the result of the check and every detail of each signature. When a signing time is not attested by a qualified time-stamp,
                the report warns about it: such a time-stamp is required for keeping electronic documents permanently. The report is named
                after the signed file (for several files, after the signature file) ending in <Code>_Validation_Report.pdf</Code>.
            </p>
        </>
    );
}
