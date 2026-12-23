import { Code, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-route" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>The author builds the route when creating or editing a document. The form has a “Signing route” card for this.</p>

            <h2>Add signers</h2>
            <Steps>
                <li>
                    In the <Ui>Find a signer</Ui> field, type at least two letters of a last name or first name.
                </li>
                <li>Click the person in the list. The cabinet adds them to the end of the route.</li>
                <li>Add the other signers the same way.</li>
                <li>If there are two or more signers, choose the signing order.</li>
            </Steps>
            <p>
                Search by one thing at a time: a last name, a first name or an email address. A last name and first name typed together find
                nothing. To take a person off the route, click <Ui>Remove</Ui> next to their name.
            </p>
            <p>A route can have up to 50 signers. Without any signers, you can save the document only as a draft.</p>

            <h2>Signing order</h2>
            <p>When there are several signers, choose one of two orders:</p>
            <ul>
                <li>
                    <Ui>Sequential</Ui> — people sign one after another. The next person is notified once the previous one has signed.{" "}
                    <Ui>Move up</Ui> and <Ui>Move down</Ui> change the order.
                </li>
                <li>
                    <Ui>Parallel</Ui> — everyone gets the document at once and signs in any order.
                </li>
            </ul>

            <h2>A signer from another organization</h2>
            <p>
                Enter this person's whole email address: a search by name covers only the people of your organization. The person must have
                permission to sign documents in their own organization. In yours, they'll see only the documents sent to them for signing.
            </p>

            <h2>Signature format</h2>
            <p>
                Usually you don't need to change the format. The cabinet chooses PAdES for a PDF and CAdES for other files. Everyone signs
                in the format set by the author, and the signatures gather in one file.
            </p>
            <p>
                If the recipient of the document requires something else, expand <Ui>Signature format for all signers</Ui> and change the
                fields you need.
            </p>
            <Table caption="Signature format fields" columns={["Field", "What it sets"]}>
                <tr>
                    <th scope="row">Choose a signing format</th>
                    <td>
                        PAdES keeps signatures inside the PDF, CAdES in a <Code>.p7s</Code> file, ASiC-E in a container with the document.
                        PAdES is only for PDF.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Signature placement</th>
                    <td>Whether the document is in the same file as the signature or separate. The field is only there for CAdES.</td>
                </tr>
                <tr>
                    <th scope="row">Signature format in the container</th>
                    <td>CAdES or XAdES. The field is only there for ASiC-E.</td>
                </tr>
                <tr>
                    <th scope="row">Signature level</th>
                    <td>How much evidence of validity is kept with the signature.</td>
                </tr>
            </Table>
            <p>
                To choose a format and level, see <Ref to="signing-formats" />. If the document already has signatures, first check{" "}
                <Ref to="documents-edit">whether they'll be kept</Ref>.
            </p>

            <h2>If the search doesn't find someone</h2>
            <p>Check what the search shows:</p>
            <ul>
                <li>
                    “Nobody found” — check the spelling or type only the last name. For a person from another organization you need the
                    whole address.
                </li>
                <li>“Everyone found is already on the route” — the person is already among the signers.</li>
                <li>If everything is typed correctly, the person may not have permission to sign documents. Contact the administrator.</li>
            </ul>

            <Related topics={["documents-saved-routes", "documents-author", "signing-formats"]} />
        </>
    );
}
