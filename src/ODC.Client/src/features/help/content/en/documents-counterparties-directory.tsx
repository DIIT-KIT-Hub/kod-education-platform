import { Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-counterparties-directory" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The directory lists the organizations and people that authors name in documents. Everyone who creates documents can read it;
                changing it needs the permission to manage counterparties.
            </p>

            <h2>Add a counterparty</h2>
            <Steps>
                <li>
                    Open <Ui>Counterparties</Ui> and click <Ui>New counterparty</Ui>.
                </li>
                <li>Choose the kind: a legal entity, a sole proprietor or an individual.</li>
                <li>
                    Enter the name and the code: EDRPOU for a legal entity, a taxpayer number for a sole proprietor. An individual may have
                    none.
                </li>
                <li>If you need to, add an address, a note and up to 20 contacts.</li>
                <li>
                    Click <Ui>Save</Ui>.
                </li>
            </Steps>
            <p>Two counterparties cannot have the same code. Only those who keep the directory see a taxpayer number in full.</p>

            <h2>Import a list from a file</h2>
            <Steps>
                <li>
                    On the page <Ui>Counterparties</Ui>, click <Ui>Import</Ui> and download the template.
                </li>
                <li>Fill it in: up to 5,000 rows, an XLSX file of up to 5 MB.</li>
                <li>
                    Choose the file and click <Ui>Check</Ui>. The cabinet shows how many counterparties will be created and updated and
                    which rows need <Ref to="exchange">correcting</Ref>.
                </li>
                <li>
                    If there are no errors, click <Ui>Import</Ui>.
                </li>
            </Steps>
            <Table caption="How the cabinet reads the file" columns={["In the file", "What happens"]}>
                <tr>
                    <th scope="row">The code is already in the directory</th>
                    <td>The counterparty is updated</td>
                </tr>
                <tr>
                    <th scope="row">An empty cell</th>
                    <td>The saved value stays</td>
                </tr>
                <tr>
                    <th scope="row">Several rows with one code</th>
                    <td>One counterparty with several contacts</td>
                </tr>
                <tr>
                    <th scope="row">At least one row with an error</th>
                    <td>Nothing is saved</td>
                </tr>
            </Table>

            <h2>Retire a counterparty</h2>
            <p>
                A counterparty that documents name cannot be deleted. On its card, click <Ui>Make inactive</Ui>: it is no longer offered for
                new documents and stays in the existing ones. The button <Ui>Inactive</Ui> above the list shows the inactive ones.
            </p>
            <Note>
                The button <Ui>Export</Ui> saves what the list shows now. That file cannot be imported: use the template.
            </Note>

            <Related topics={["documents-counterparties", "admin-document-types", "roles-permissions"]} />
        </>
    );
}
