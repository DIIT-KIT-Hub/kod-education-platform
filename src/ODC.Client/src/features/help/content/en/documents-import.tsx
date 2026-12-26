import { Note, Ref, Related, Steps, Table, Tip, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-import" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A document already signed in another service can be kept in the cabinet beside the others. The cabinet checks its
                signatures, shows the result and stores the received file without any changes.
            </p>

            <h2>Import documents</h2>
            <Steps>
                <li>
                    Open <Ui>Documents</Ui> and press <Ui>Import</Ui>.
                </li>
                <li>Add the files: signed PDFs, ASiC containers (.asice, .asics) or .p7s files. You can add up to 20 files at a time.</li>
                <li>
                    Choose the <Ui>Unit</Ui> and, if needed, the <Ui>Type for all documents</Ui>.
                </li>
                <li>
                    Press <Ui>Check the files</Ui>. The cabinet stores nothing at this step.
                </li>
                <li>
                    Look through the results and correct the titles, dates, counterparties and tags. If the type of a document has fields of
                    its own, fill in the required ones: you can't import without them.
                </li>
                <li>
                    Press <Ui>Import</Ui>.
                </li>
            </Steps>
            <p>The files the cabinet refused are not imported. The reason is shown beside each of them.</p>

            <h2>If the signature was saved separately</h2>
            <p>
                Sometimes the signature is a file of its own, for example contract.pdf and contract.pdf.p7s. Add both: the cabinet pairs
                them by their names. If it got a pair wrong, choose the right file in the <Ui>Original</Ui> field.
            </p>

            <h2>What the results mean</h2>
            <Table caption="Results of checking a signature" columns={["Result", "What it means"]}>
                <tr>
                    <th scope="row">Valid</th>
                    <td>The signature matches the file, and a time-stamp proves that the certificate was in force then.</td>
                </tr>
                <tr>
                    <th scope="row">Valid, time not proven</th>
                    <td>
                        The signature matches the file, and the certificate was in force when it was checked. Nothing proves when exactly
                        the file was signed.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Not fully confirmed</th>
                    <td>
                        The cabinet cannot tell whether the signature is valid. For example, the certificate has expired and there is no
                        time-stamp, or the provider is not on the trust list. The reason is shown beside it.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Not valid</th>
                    <td>The signature does not match the file or the certificate.</td>
                </tr>
            </Table>
            <Note title="The cabinet does not confirm who signed">
                The signer's name comes from the certificate. The cabinet does not connect such a signature with an account, even when the
                names are the same.
            </Note>
            <p>
                The cabinet does not accept a file in which it could confirm no signature. This can happen with an old document without a
                time-stamp when the certificate has already expired.
            </p>

            <h2>What you can do with an imported document</h2>
            <ul>
                <li>Read and download it: the document itself or the received file with all the signatures.</li>
                <li>
                    Link it with other documents, <Ref to="documents-archive">move it to the archive</Ref> and take it back.
                </li>
                <li>
                    Print the <Ref to="documents-sheet">sheet of signatures</Ref> with a verification code. The verification page says that
                    the document was imported.
                </li>
            </ul>
            <p>
                Such a document cannot be changed, signed in the cabinet, sent along a route or deleted. Counterparties, fields and
                tags are set only during the import.
            </p>

            <h2>Check the signatures again</h2>
            <p>
                A certificate may be revoked and the trust list updated. To get fresh results, open the document and press{" "}
                <Ui>Check again</Ui>. The button is shown to whoever imported the document and to those who manage documents. If the check
                fails, the previous results stay.
            </p>
            <Tip>
                To find all such documents, choose the origin <Ui>Imported</Ui> in the <Ref to="documents-filters">filters</Ref>.
            </Tip>

            <Related topics={["documents-sheet", "documents-archive", "documents-filters"]} />
        </>
    );
}
