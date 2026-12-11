import { Code, Table, Tip, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-formats" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The cabinet offers every format, type, level and algorithm of a qualified electronic signature. First choose the format (
                <Ui>Choose the format to sign the document in</Ui>), then the <Ui>Signature algorithm</Ui>, the <Ui>Signature type</Ui> and
                the <Ui>Signature format</Ui>.
            </p>
            <h2>Format</h2>
            <Table>
                <thead>
                    <tr>
                        <th>Format</th>
                        <th>Result</th>
                        <th>When to choose it</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>
                            <Ui>XAdES. Data and signature are stored in an XML file (*.xml)</Ui>
                        </td>
                        <td>
                            <Code>*.xml</Code>
                        </td>
                        <td>
                            An XML signature; several files can be signed at once. Needed when the recipient requires XML. It is not offered
                            for a new document route: XAdES signatures are not gathered in one file.
                        </td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>PAdES. Data and signature are stored in a PDF file (*.pdf)</Ui>
                        </td>
                        <td>
                            <Code>*.pdf</Code>
                        </td>
                        <td>The signature inside the PDF — the document opens in any PDF viewer. Only for a single PDF file.</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>CAdES. Data and signature are stored in a CMS file (*.p7s)</Ui>
                        </td>
                        <td>
                            <Code>*.p7s</Code>
                        </td>
                        <td>A universal format for any single file. The most common one in Ukraine.</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>ASIC-E. Data and signature are stored in an archive (extended format)</Ui>
                        </td>
                        <td>
                            <Code>*.asice</Code>
                        </td>
                        <td>
                            A container (archive) with one or several files and the signature. The recommended format (marked
                            “(recommended)” in the list): the file signing wizard chooses it first. In a document's route every next
                            signature is added to the same container.
                        </td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>ASIC-S. Data and signature are stored in an archive (simple format)</Ui>
                        </td>
                        <td>
                            <Code>*.asics</Code>
                        </td>
                        <td>
                            A container (archive) with one file and the signature. No other signature can be added to a signed ASIC-S
                            container, so this format is not offered for a new document route.
                        </td>
                    </tr>
                </tbody>
            </Table>
            <h2>Signature algorithm</h2>
            <p>
                <Ui>DSTU 4145 with DSTU 7564</Ui> (chosen at first) or <Ui>DSTU 4145 with GOST 34.311</Ui> — the hash function a DSTU 4145
                key signs with. ECDSA and RSA keys sign with their own algorithm whatever is chosen. Every signer chooses the algorithm when
                signing — for files and for a document alike (on the <Ui>Key and signature</Ui> step); a document's route does not set it.
            </p>
            <h2>Signature type</h2>
            <ul>
                <li>
                    For CAdES and XAdES: <Ui>Signature and data in separate files (detached)</Ui> — the signature file sits next to the
                    original — or <Ui>Signature and data in one file (enveloped)</Ui> — one file holds both the document and the signature.
                    In XAdES the second type places the signature inside the XML document itself, so it suits a single XML file only: for
                    another file or several files an explanation appears under the field, and you cannot go on until you choose detached.
                </li>
                <li>
                    For ASIC-E and ASIC-S — which signature the container holds: <Ui>CAdES</Ui> or <Ui>XAdES</Ui>. The list of signature
                    formats below depends on it. At first ASIC-E holds XAdES and ASIC-S holds CAdES.
                </li>
                <li>PAdES has no type: the signature is always inside the PDF.</li>
            </ul>
            <h2>Signature format</h2>
            <p>For CAdES (and CAdES in a container), the first one is chosen at first:</p>
            <Table>
                <thead>
                    <tr>
                        <th>Signature format</th>
                        <th>What it contains</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>
                            <Ui>CAdES-X Long – Long-term with full CA data for verification</Ui>
                        </td>
                        <td>
                            A time-stamp, proof that the certificate was valid at the time of signing and the full data of the provider (CA)
                            for verification: the signature can be verified years later, even after the certificate has expired.
                        </td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>CAdES-X Long – Long-term with full data for verification</Ui>
                        </td>
                        <td>A time-stamp and the full data for verifying the signer's certificate.</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>CAdES-C – references to the full verification data are added</Ui>
                        </td>
                        <td>A time-stamp and references to the verification data (the data itself stays with the provider).</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>CAdES-T – the signing time of the file is added</Ui>
                        </td>
                        <td>A qualified time-stamp from the provider: the exact, proven time of signing.</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>CAdES-BES – basic verification of authenticity and integrity of the data</Ui>
                        </td>
                        <td>Only the signature and the certificate. The signing time comes from your computer's clock.</td>
                    </tr>
                </tbody>
            </Table>
            <p>For XAdES (and XAdES in a container) and PAdES — the same four, with the format's name in front; B-LT is chosen at first:</p>
            <Table>
                <thead>
                    <tr>
                        <th>Signature format</th>
                        <th>What it contains</th>
                    </tr>
                </thead>
                <tbody>
                    <tr>
                        <td>
                            <Ui>XAdES-B-LTA – e-signature for long-term (archival) storage</Ui>
                        </td>
                        <td>Everything of B-LT plus an archive time-stamp for storage over many years.</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>XAdES-B-LT – full verification data are added</Ui>
                        </td>
                        <td>
                            A time-stamp, proof that the certificate was valid at the time of signing and the certificate chain: the
                            signature can be verified years later.
                        </td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>XAdES-B-T – the signing time of the file is added</Ui>
                        </td>
                        <td>A qualified time-stamp from the provider.</td>
                    </tr>
                    <tr>
                        <td>
                            <Ui>XAdES-B-B – basic verification of authenticity and integrity of the data</Ui>
                        </td>
                        <td>Only the signature and the certificate.</td>
                    </tr>
                </tbody>
            </Table>
            <Tip>
                Unless the recipient requires something else, keep what is offered: ASIC-E for files, PAdES for a PDF in a route. The
                summary before signing, the document card and the list of signed files show the signature format briefly: “CAdES-X Long
                (full CA data)”, “CAdES-T”, “XAdES-B-LT”, “PAdES-B-LTA”.
            </Tip>
        </>
    );
}
