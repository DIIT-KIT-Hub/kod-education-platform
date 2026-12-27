import { Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-capture" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The cabinet can read the text of the file you chose and suggest what to enter on the document's card. It only suggests: no
                value gets into a field until you click <Ui>Take</Ui>.
            </p>

            <h2>Take a value from the file</h2>
            <Steps>
                <li>Choose the file. While the cabinet reads it, you can go on filling in the fields.</li>
                <li>
                    Look at the suggestions under the empty fields. Under each value you can see why it is suggested and its place in the
                    file.
                </li>
                <li>
                    Compare the value with the document and click <Ui>Take</Ui>. You can change it like any other.
                </li>
                <li>
                    If a suggestion doesn't fit, click <Ui>Remove</Ui> or simply enter your own value.
                </li>
            </Steps>
            <p>
                The cabinet never changes a field that is filled in. If the file has another value, you see “In the file: …” under the
                field. Suggestions you didn't take disappear when you save the document.
            </p>
            <p>
                In a saved draft, click <Ui>Find data in the file</Ui> first.
            </p>

            <h2>What the cabinet looks for</h2>
            <ul>
                <li>the document type — by words in the text, such as “Invoice” in the title;</li>
                <li>the number and the date of the document;</li>
                <li>the counterparty — by its code or name, also in the organization's directory;</li>
                <li>the amount and the currency;</li>
                <li>in an incoming letter — the document of yours it answers.</li>
            </ul>
            <p>
                If the file looks equally like two types, the cabinet shows both and you choose. It looks for the custom fields of a type
                only if the administrator <Ref to="admin-document-types">said what they mean</Ref>.
            </p>

            <h2>How far you can rely on a suggestion</h2>
            <Table caption="Levels of suggestions" columns={["Level", "What it means"]}>
                <tr>
                    <th scope="row">Reliable</th>
                    <td>Several signs confirm the value. For example, the counterparty's code is valid and is in the directory.</td>
                </tr>
                <tr>
                    <th scope="row">Check it</th>
                    <td>The value looks right, but you need to compare it with the document.</td>
                </tr>
                <tr>
                    <th scope="row">Possible</th>
                    <td>There are few signs, or the file has several similar values.</td>
                </tr>
            </Table>
            <Note>
                The cabinet follows fixed rules and uses no artificial intelligence. It can be wrong or miss something, so check the
                reliable values too.
            </Note>

            <h2>If the file is a scan</h2>
            <p>
                A scan is a picture and has no text in it. Click <Ui>Recognize the scan</Ui> if the cabinet offers this button. Recognized
                words may contain mistakes, so such values are marked “From a scan — mistakes are possible”.
            </p>

            <h2>Checks on the document's card</h2>
            <p>
                The author and those who manage the document see the block <Ui>Checks</Ui> on its card. It may show:
            </p>
            <ul>
                <li>which details were found in the text of the file;</li>
                <li>whether the amount fits within the amount of the linked contract;</li>
                <li>documents of the same counterparty with the same number.</li>
            </ul>
            <p>
                “Not found in the text” only means that the cabinet didn't see such words. The detail may be in a picture or written in
                another way. The cabinet doesn't judge whether the document is correct and doesn't stop you from sending it.
            </p>
            <p>The cabinet compares the amounts only of the documents you have access to.</p>

            <Related topics={["documents-create", "documents-registration", "documents-contracts"]} />
        </>
    );
}
