import { Code, Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-formats" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                If the recipient hasn't named a format, keep the one the cabinet offers and its default level. Otherwise start with the
                table.
            </p>

            <h2>Which format to choose</h2>
            <Table caption="Signature formats for different needs" columns={["What you need", "Format", "What you get"]}>
                <tr>
                    <th scope="row">Sign one or several files of your own</th>
                    <td>ASiC-E</td>
                    <td>
                        An <Code>.asice</Code> archive with the files and the signature
                    </td>
                </tr>
                <tr>
                    <th scope="row">Sign a PDF that opens as an ordinary document</th>
                    <td>PAdES</td>
                    <td>
                        A <Code>.pdf</Code> file with the signature inside
                    </td>
                </tr>
                <tr>
                    <th scope="row">
                        Send the <Code>.p7s</Code> signature the recipient asks for
                    </th>
                    <td>CAdES</td>
                    <td>
                        A <Code>.p7s</Code> file for one file
                    </td>
                </tr>
                <tr>
                    <th scope="row">Submit data to a registry or a program that works with XML</th>
                    <td>XAdES</td>
                    <td>
                        An <Code>.xml</Code> file for one or several files
                    </td>
                </tr>
                <tr>
                    <th scope="row">
                        Send the <Code>.asics</Code> archive the recipient asks for
                    </th>
                    <td>ASiC-S</td>
                    <td>
                        An <Code>.asics</Code> archive with one file and the signature
                    </td>
                </tr>
            </Table>
            <p>
                An ordinary PDF viewer may not recognize a signature made to the Ukrainian DSTU standard. That doesn't make it invalid:{" "}
                <Ref to="signing-verify">verify the file in the cabinet</Ref>.
            </p>

            <h2>Signature apart from the data or with it</h2>
            <p>
                For CAdES and XAdES, choose the <Ui>Signature placement</Ui>:
            </p>
            <ul>
                <li>
                    <Ui>Signature and data in separate files (detached)</Ui> is the default. Send the recipient both files and don't change
                    the original, or the signature will no longer be valid.
                </li>
                <li>
                    <Ui>Signature and data in one file (enveloped)</Ui> means you send only the signed file. In XAdES this works for a
                    single XML file only.
                </li>
            </ul>
            <p>In PAdES, ASiC-E and ASiC-S the signature and the data are always in one file.</p>

            <h2>Which level to choose</h2>
            <p>
                The level decides how long the signature can be reliably verified. Each level in the table adds data to the one before it.
            </p>
            <Table
                caption="Signature levels from the simplest to the archival one"
                columns={["What the signature contains", "Levels", "When to choose"]}
            >
                <tr>
                    <th scope="row">The signature only</th>
                    <td>CAdES-BES, XAdES-B-B, PAdES-B-B</td>
                    <td>The file will be verified soon. The signing time comes from your computer.</td>
                </tr>
                <tr>
                    <th scope="row">A timestamp</th>
                    <td>CAdES-T, XAdES-B-T, PAdES-B-T</td>
                    <td>You need to prove when the file was signed: the provider certifies the time.</td>
                </tr>
                <tr>
                    <th scope="row">References to the verification data</th>
                    <td>CAdES-C</td>
                    <td>The recipient explicitly requires this level.</td>
                </tr>
                <tr>
                    <th scope="row">Full verification data</th>
                    <td>CAdES-X Long, XAdES-B-LT, PAdES-B-LT</td>
                    <td>The default. The signature can be verified even after the certificate expires.</td>
                </tr>
                <tr>
                    <th scope="row">An archival timestamp</th>
                    <td>XAdES-B-LTA, PAdES-B-LTA</td>
                    <td>The file will be stored for many years.</td>
                </tr>
            </Table>
            <p>
                CAdES-X Long comes in two variants. The default one, “with full CA data for verification”, also contains the provider's own
                certificates.
            </p>

            <h2>Format of a document in the cabinet</h2>
            <p>
                The author chooses the format and level of a document's signature, and the signers can't change them. The cabinet offers
                PAdES for a PDF and CAdES for other files, while ASiC-E suits any file. In these formats the signatures of everyone on the
                route are gathered in one file.
            </p>

            <Related topics={["signing-wizard", "documents-route", "signing-verify"]} />
        </>
    );
}
