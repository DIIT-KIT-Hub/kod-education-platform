import { Code, Figure, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-verify" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>You can verify any signed file, including one made outside the cabinet. The file stays on your device.</p>
            <Steps>
                <li>
                    Open <Ui>Document workflow</Ui> → <Ui>Sign a file</Ui> and go to the <Ui>Verify</Ui> tab.
                </li>
                <li>
                    Drag the signed file into the area on the page, or click it. <Code>.p7s</Code>, <Code>.pdf</Code>, <Code>.xml</Code>,{" "}
                    <Code>.asics</Code> and <Code>.asice</Code> files will do.
                </li>
                <li>If the signature is kept apart from the data, add the original too.</li>
            </Steps>
            <p>Verification starts at once. The cabinet shows the overall result and, below it, the details of every signer.</p>
            <Figure name="signing-verify" alt="The Verify tab of the file signing page: the area for the signed file and the original" />

            <h2>What the result means</h2>
            <Table caption="Results of verifying a signed file" columns={["Result", "What it means"]}>
                <tr>
                    <th scope="row">“Signatures are valid”</th>
                    <td>The file hasn't been changed since it was signed. Next, check who signed it.</td>
                </tr>
                <tr>
                    <th scope="row">“The file was changed after the last signature”</th>
                    <td>Something was added to the file after it was signed. Ask the sender for the signed file again.</td>
                </tr>
                <tr>
                    <th scope="row">“The PDF's structure could not be checked”</th>
                    <td>The cabinet can't tell whether the PDF was changed after signing. Don't treat such a signature as valid.</td>
                </tr>
                <tr>
                    <th scope="row">“Verification failed”</th>
                    <td>
                        The reason is written next to it. What to do next: <Ref to="signing-problems" />.
                    </td>
                </tr>
            </Table>

            <h2>What to look at</h2>
            <p>A valid signature doesn't yet mean that the right person signed. Select the signer's row to unfold their details:</p>
            <ul>
                <li>
                    <Ui>Full name</Ui> and <Ui>Taxpayer ID</Ui> — is this the person you expected to sign;
                </li>
                <li>
                    <Ui>Organization (institution)</Ui> and <Ui>Position</Ui> — does the person act for an organization, if the certificate
                    says so;
                </li>
                <li>
                    <Ui>Signing time</Ui> — is it confirmed by the provider's timestamp or taken from the signer's computer;
                </li>
                <li>
                    <Ui>Signature type</Ui> — qualified or advanced, if you need one of them in particular;
                </li>
                <li>
                    <Ui>Certificate issued by</Ui> — which provider vouched for the person's identity.
                </li>
            </ul>
            <p>
                The mark “Needs attention” next to a signer means their details deserve a closer look. In a file with many signatures, find
                a person by name or organization, or keep only the signatures that need attention in the list.
            </p>

            <h2>Report and original</h2>
            <p>
                To prove the verification, download the report: its link carries the date of the check. It is a PDF file with the same
                details.
            </p>
            <p>
                If a <Code>.p7s</Code> file also contains the data itself, the cabinet offers the original without the signature for
                download.
            </p>

            <Related topics={["signing-formats", "signing-problems", "documents-files"]} />
        </>
    );
}
