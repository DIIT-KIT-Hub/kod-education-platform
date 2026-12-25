import { Note, Ref, Related, Steps, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-seal" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An electronic seal confirms that a document comes from the organization. An employee allowed to do so applies it with the key
                of the organization's seal, not with their own.
            </p>

            <h2>Add the seal to a route</h2>
            <Steps>
                <li>
                    On the route of the document, choose the role <Ui>Applies the organization's seal</Ui>.
                </li>
                <li>Choose the stage. The seal usually comes after the head's signature, that is, on the last stage.</li>
                <li>Find the employee. The search shows only those allowed to apply the seal.</li>
            </Steps>
            <p>
                A stage can have one seal, and the whole route up to three. A person from another organization can't apply the seal. If the
                head both signs and keeps the seal, choose another employee for the seal: everyone has one role on a route.
            </p>

            <h2>Apply the seal</h2>
            <Steps>
                <li>
                    Open the document from the notification or the tab <Ui>Waiting for me</Ui> and check the file.
                </li>
                <li>
                    Click <Ui>Apply the seal</Ui>.
                </li>
                <li>
                    Choose the key file of the seal, enter the password and click <Ui>Read key</Ui>.
                </li>
                <li>
                    Click <Ui>Apply the seal</Ui>.
                </li>
            </Steps>
            <p>
                The key and the password never leave the browser. If the seal shouldn't be applied, click <Ui>Decline</Ui> and explain why:
                the document goes back to its author.
            </p>
            <Warning title="The cabinet checks whose seal it is">
                The EDRPOU code in the certificate must match the code of the organization the document belongs to. The server accepts neither
                a personal key instead of the seal nor the seal of another organization.
            </Warning>

            <h2>Where the seal is shown</h2>
            <p>
                On the document card, the signature sheet and the verification protocol, the seal stands apart from the signatures: with the
                organization's name, its code and the name of whoever applied it. The public verification page shows only the organization's
                name, not the employee's.
            </p>

            <h2>The seal journal</h2>
            <p>
                The button <Ui>Seal journal</Ui> on the documents page opens the list of every use. It is open to those who apply the seal and
                those who view the audit log. You can filter it by days and by employee and save it as XLSX or CSV.
            </p>
            <p>If you have no access to a document, the journal shows only its number.</p>

            <h2>If the seal doesn't work yet</h2>
            <p>
                An administrator has to do two things: enter the organization's EDRPOU code (<Ref to="structure-manage" />) and give the
                employee the permission <Ui>Apply the organization's seal</Ui>.
            </p>
            <Note>Only file keys of a seal are supported.</Note>

            <Related topics={["documents-route", "documents-sign", "signing-keys"]} />
        </>
    );
}
