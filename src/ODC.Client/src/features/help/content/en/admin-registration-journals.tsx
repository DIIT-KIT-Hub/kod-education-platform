import { Note, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-registration-journals" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Every organization has three journals from the start: for incoming, outgoing and internal documents. You can change their
                indexes or create journals of your own.
            </p>

            <h2>Create a journal</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Registration journals</Ui> and click <Ui>New journal</Ui>.
                </li>
                <li>Enter the name, the code and which documents it registers. The code and the kind can't be changed later.</li>
                <li>Set the index template. The example under the field shows the finished index at once.</li>
                <li>If the journal is only for some units, tick them. The units under them are included.</li>
                <li>
                    Click <Ui>Save</Ui>.
                </li>
            </Steps>

            <h2>Compose the index template</h2>
            <p>
                Combine your own text with marks. The year is required, since the counter starts again from one every year. Two journals, or
                a journal and a document type, can't have the same template.
            </p>
            <Table caption="Marks of the index template" columns={["Mark", "What takes its place"]}>
                <tr>
                    <th scope="row">{"{n}"}</th>
                    <td>The sequence number. Required.</td>
                </tr>
                <tr>
                    <th scope="row">{"{yyyy}, {yy}"}</th>
                    <td>The year in four or two digits.</td>
                </tr>
                <tr>
                    <th scope="row">{"{mm}"}</th>
                    <td>The month.</td>
                </tr>
                <tr>
                    <th scope="row">{"{j}"}</th>
                    <td>The code of the journal.</td>
                </tr>
                <tr>
                    <th scope="row">{"{code}, {unit}"}</th>
                    <td>The code of the document type and the code of the unit.</td>
                </tr>
            </Table>

            <h2>Give the number at registration</h2>
            <p>
                Usually a document has a number from the very beginning. To give it only after the route ends, open the document type and
                choose <Ui>The number is given</Ui> → <Ui>When it is registered in a journal</Ui>. If you choose a journal too, the cabinet
                registers the document by itself. Without one, the document waits for a registrar.
            </p>
            <Note>
                The file is signed before the registration, so it won't contain the number. If the number has to stand in the document
                itself, keep giving it when the document is created.
            </Note>

            <h2>Decide who registers</h2>
            <p>
                The permission to register documents lets a person register them, and the one for registration journals lets a person set
                the journals up. A registrar works with the documents of the organizations where they hold the permission.
            </p>

            <h2>Retire a journal</h2>
            <p>
                Clear <Ui>Active</Ui>: no new documents are registered in the journal, and its entries stay. You can delete only a journal
                of your own that has no entries.
            </p>

            <Related topics={["documents-registration", "admin-document-types", "roles-permissions"]} />
        </>
    );
}
