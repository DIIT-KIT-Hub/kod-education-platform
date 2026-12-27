import { Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-document-types" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A type decides which fields the author of a document fills in, what the registration number looks like and which route the
                document starts with. An organization and all organizations inside it share the same types.
            </p>

            <h2>Create a type</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Document types</Ui> and click <Ui>New type</Ui>.
                </li>
                <li>Enter a name and a code. The code can't be changed later.</li>
                <li>If you need to, choose a default route and a number template and add custom fields.</li>
                <li>
                    Click <Ui>Save</Ui>.
                </li>
            </Steps>
            <p>
                Twelve built-in types, such as an order or a contract, are there from the start. Their names and codes are fixed, but you
                can set up their fields, number and route.
            </p>

            <h2>Add custom fields</h2>
            <p>
                A type can have up to 20 fields. The arrow buttons change their order. The author has to fill in a required field before
                saving the document.
            </p>
            <Table caption="Field types" columns={["Type", "What it is for"]}>
                <tr>
                    <th scope="row">Line of text</th>
                    <td>A counterparty, an address, a project name. Up to 500 characters.</td>
                </tr>
                <tr>
                    <th scope="row">Several lines of text</th>
                    <td>Terms, explanations. Up to 4,000 characters.</td>
                </tr>
                <tr>
                    <th scope="row">Number</th>
                    <td>An amount, a quantity.</td>
                </tr>
                <tr>
                    <th scope="row">Date</th>
                    <td>An end date, the date of an event.</td>
                </tr>
                <tr>
                    <th scope="row">Choice from a list</th>
                    <td>One of your values. Up to 50 options, each on a new line.</td>
                </tr>
                <tr>
                    <th scope="row">“Yes” or “no” mark</th>
                    <td>A condition the author confirms.</td>
                </tr>
            </Table>
            <Note>Existing documents keep their values even if you change or remove a field.</Note>

            <h2>Teach the cabinet to recognize the type</h2>
            <p>
                The cabinet can read a file and <Ref to="documents-capture">suggest the type and the values of the fields</Ref> to the
                author. The words it recognizes the type by are under <Ui>How to recognize it</Ui>.
            </p>
            <Steps>
                <li>
                    Click <Ui>Change the signs</Ui> or <Ui>Add a sign</Ui>.
                </li>
                <li>Enter words that such documents contain and say where to look for them: in the title or anywhere.</li>
                <li>Say how strongly they point to this type. Words typical of another type can point away from it.</li>
            </Steps>
            <p>
                To have the cabinet look for the value of a custom field, choose <Ui>What to look for in the file</Ui> in it: a number, a
                date, an amount or a currency. The button <Ui>Restore the built-in signs</Ui> brings back the original signs of a built-in
                type.
            </p>

            <h2>Set up the number</h2>
            <p>
                A template can combine your own text with placeholders. The example under the field shows the finished number right away. A
                new template applies only to new documents.
            </p>
            <Table caption="Placeholders of the number template" columns={["Placeholder", "What takes its place"]}>
                <tr>
                    <th scope="row">{"{n}"}</th>
                    <td>The sequence number. This placeholder is required.</td>
                </tr>
                <tr>
                    <th scope="row">{"{yyyy}"}</th>
                    <td>The year in four digits.</td>
                </tr>
                <tr>
                    <th scope="row">{"{yy}"}</th>
                    <td>The year in two digits.</td>
                </tr>
                <tr>
                    <th scope="row">{"{mm}"}</th>
                    <td>The month.</td>
                </tr>
                <tr>
                    <th scope="row">{"{code}"}</th>
                    <td>The code of the document type.</td>
                </tr>
                <tr>
                    <th scope="row">{"{unit}"}</th>
                    <td>The code of the unit.</td>
                </tr>
            </Table>
            <p>
                Usually all types share one counter. If you choose <Ui>Separate numbering for this type</Ui>, its numbers run on their own
                and start again from one every year. The template must then contain the year and can't be the same as another type's.
            </p>

            <h2>Remove a type you don't need</h2>
            <p>
                Clear <Ui>Active</Ui>: authors can no longer choose the type, and existing documents keep it. You can delete only a type of
                your own that no document has.
            </p>

            <Related
                topics={[
                    "admin-document-packs",
                    "admin-letterheads",
                    "documents-fields",
                    "documents-saved-routes",
                    "admin-registration-journals",
                    "roles-permissions",
                ]}
            />
        </>
    );
}
