import { Code, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-route" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The route sets who works with a document and in what order. The author builds it when creating or editing the document, in
                the “Document route” card.
            </p>

            <h2>Add participants</h2>
            <Steps>
                <li>
                    In the <Ui>What they are asked to do</Ui> field, choose the person's role.
                </li>
                <li>
                    In the <Ui>Where to add</Ui> field, choose <Ui>New stage</Ui> or one of the existing stages.
                </li>
                <li>
                    In the <Ui>Find a participant</Ui> field, type at least two letters of a last name or first name and click the person in
                    the list.
                </li>
                <li>Add the other participants the same way.</li>
            </Steps>
            <p>
                You can search by a last name, a first name, both together or an email address. To take a person off the route, click{" "}
                <Ui>Remove</Ui> next to their name. You change their role there too.
            </p>
            <Table caption="Roles of the participants" columns={["Role", "What the person does", "Does the route wait for them"]}>
                <tr>
                    <th scope="row">Signs</th>
                    <td>Adds an electronic signature with their key, or declines with a reason.</td>
                    <td>Yes</td>
                </tr>
                <tr>
                    <th scope="row">Applies the organization's seal</th>
                    <td>Applies the electronic seal with the organization's key, or declines with a reason.</td>
                    <td>Yes</td>
                </tr>
                <tr>
                    <th scope="row">Approves</th>
                    <td>Approves the document or declines it with a reason. No key is needed.</td>
                    <td>Yes</td>
                </tr>
                <tr>
                    <th scope="row">Acknowledges</th>
                    <td>Confirms that they have read the document. No key is needed.</td>
                    <td>Yes</td>
                </tr>
                <tr>
                    <th scope="row">Gets a copy</th>
                    <td>Can open the document and is notified about it.</td>
                    <td>No</td>
                </tr>
            </Table>
            <p>
                A route can have up to 50 participants, and each person has one role on it. To send the document, you need at least one
                participant who signs, applies the seal, approves or acknowledges. Without one, you can save the document only as a draft.
            </p>

            <h2>Stages of the route</h2>
            <p>
                People of one stage work at the same time, in any order. The next stage opens once everyone the route waits for has finished
                the one before. That is also when its participants are notified.
            </p>
            <ul>
                <li>To have people act one after another, add each of them to a stage of their own.</li>
                <li>To have them act at the same time, add them to one stage.</li>
                <li>
                    To move a person, click <Ui>To an earlier stage</Ui> or <Ui>To a later stage</Ui>. The arrow buttons next to a stage's
                    name move the whole stage.
                </li>
            </ul>
            <p>For example, a lawyer and an accountant approve the document in the first stage, and the head signs it in the second.</p>

            <h2>A participant from another organization</h2>
            <p>
                Enter this person's whole email address: a search by name covers only the people of your organization. In their own
                organization the person must have access to documents and, to sign, permission to sign them. In yours, they'll see only the
                documents sent to them along a route.
            </p>

            <h2>Signature format</h2>
            <p>
                If the route has signers, you can choose the format of their signatures. Usually you don't need to change it. The cabinet
                chooses PAdES for a PDF and CAdES for other files. Everyone signs in the format set by the author, and the signatures gather
                in one file.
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
                <li>“Everyone found is already on the route” — the person is already on the route.</li>
                <li>
                    If everything is typed correctly, the person may lack a permission they need: to sign documents or to view them. Contact
                    the administrator.
                </li>
            </ul>

            <Related topics={["documents-saved-routes", "documents-author", "signing-formats"]} />
        </>
    );
}
