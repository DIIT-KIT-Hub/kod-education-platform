import { Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-edit" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Only the author can edit a document, and only while its status is “Draft” or “Declined”. If the document is in progress,{" "}
                <Ref to="documents-author">withdraw it</Ref> first.
            </p>
            <Steps>
                <li>
                    Open the document and click <Ui>Edit</Ui>.
                </li>
                <li>
                    Make your changes. To add another file, click <Ui>Replace file</Ui>.
                </li>
                <li>
                    Click <Ui>Save and send for signing</Ui> or, if there are no signers, <Ui>Save and send along the route</Ui>.
                </li>
            </Steps>
            <p>
                The participants of the route get the corrected document. If it's too early to send it, click <Ui>Save changes</Ui>: the
                document's status stays the same. Until you send the document again, the participants keep seeing the version they received
                before.
            </p>
            <p>
                If the document was changed meanwhile in another tab or on another device, the cabinet doesn't save your changes but keeps
                them in the form. Copy what you need, click <Ui>Load the current version</Ui> and make the changes again.
            </p>

            <h2>What happens to the signatures</h2>
            <p>
                A document that someone declined to sign may already have other people's signatures. Whether they're kept depends on what
                you change. Approvals and acknowledgements always have to be given again once the document is sent again.
            </p>
            <Table
                caption="How changes affect existing signatures"
                columns={["What you change", "What happens to the signatures", "Who signs next"]}
            >
                <tr>
                    <th scope="row">The title, type, unit or description</th>
                    <td>They're kept</td>
                    <td>Those who haven't signed yet</td>
                </tr>
                <tr>
                    <th scope="row">The stages of the route or the signature level</th>
                    <td>They're kept</td>
                    <td>Those who haven't signed yet</td>
                </tr>
                <tr>
                    <th scope="row">You add a signer or remove one who hasn't signed yet</th>
                    <td>They're kept</td>
                    <td>New signers and those who haven't signed yet</td>
                </tr>
                <tr>
                    <th scope="row">You remove a person who has already signed, or change their role</th>
                    <td>All are annulled</td>
                    <td>Everyone left on the route</td>
                </tr>
                <tr>
                    <th scope="row">The document file</th>
                    <td>All are annulled</td>
                    <td>All signers</td>
                </tr>
                <tr>
                    <th scope="row">The signature format or placement</th>
                    <td>All are annulled</td>
                    <td>All signers</td>
                </tr>
            </Table>
            <p>
                In older documents in the XAdES and ASiC-S formats, every signature is separate. If you remove a person who signed such a
                document, only their signature is annulled.
            </p>
            <Warning>
                Annulled signatures can't be restored. Even if you bring the former file back, people will have to sign the document again.
            </Warning>
            <p>
                The form warns you about annulled signatures before you save. They stay on the document's page together with the version
                they signed.
            </p>

            <h2>If the document can't be changed</h2>
            <p>
                The page “The document cannot be changed” appears when the document has been sent, signed, approved or moved to the archive.
                Until someone signs, you can withdraw the document. A signed or approved document can't be changed: create a new one.
            </p>

            <Related topics={["documents-author", "documents-route", "documents-reject"]} />
        </>
    );
}
