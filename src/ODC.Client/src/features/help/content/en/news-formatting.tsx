import { Kbd, Note, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "news-formatting" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The buttons above the <Ui>Text</Ui> field work on the selected text or on the paragraph with the cursor. Point at a button
                to see its name.
            </p>
            <h2>Text and paragraphs</h2>
            <Table caption="Ways to format the text" columns={["What you need", "What to use"]}>
                <tr>
                    <th scope="row">Divide the text into parts</th>
                    <td>
                        <Ui>Heading</Ui>, <Ui>Subheading</Ui> or <Ui>Small heading</Ui>. <Ui>Normal text</Ui> brings back an ordinary
                        paragraph.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Make words stand out</th>
                    <td>
                        <Ui>Bold</Ui>, <Ui>Italic</Ui>, <Ui>Underline</Ui>, <Ui>Strikethrough</Ui> or <Ui>Code</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">List things</th>
                    <td>
                        <Ui>Bulleted list</Ui> or <Ui>Numbered list</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">Set a thought apart</th>
                    <td>
                        <Ui>Quote</Ui> or <Ui>Divider</Ui>, a horizontal line
                    </td>
                </tr>
                <tr>
                    <th scope="row">Align a paragraph</th>
                    <td>
                        <Ui>Align left</Ui>, <Ui>Center</Ui> or <Ui>Align right</Ui>
                    </td>
                </tr>
            </Table>
            <p>
                The most common actions have keyboard shortcuts: <Kbd>Ctrl + B</Kbd> for bold, <Kbd>Ctrl + I</Kbd> for italic and{" "}
                <Kbd>Ctrl + U</Kbd> for underline. <Kbd>Ctrl + Z</Kbd> undoes the last action, and <Kbd>Ctrl + Shift + Z</Kbd> redoes it.
            </p>
            <h2>Links</h2>
            <Steps>
                <li>
                    Select the words that should become a link and click <Ui>Link</Ui>.
                </li>
                <li>
                    Paste the address into <Ui>Link address</Ui>. It can be a website, an email address, a phone number or a page of the
                    cabinet.
                </li>
                <li>
                    Click <Ui>Apply</Ui>.
                </li>
            </Steps>
            <p>
                To keep only the words, put the cursor on them and click <Ui>Remove link</Ui>.
            </p>
            <h2>Photos and galleries</h2>
            <p>
                <Ui>Photo in the text</Ui> inserts a photo as wide as the text. <Ui>Photo gallery</Ui> shows several photos as small tiles.
                Either way you can choose several files at once, and readers can open every photo full screen.
            </p>
            <p>
                You can also paste a photo into the text with <Kbd>Ctrl + V</Kbd> or drag it there with the mouse. To add to an existing
                gallery, put the cursor in it and click <Ui>Photo gallery</Ui> again.
            </p>
            <p>
                JPEG, PNG, WebP, AVIF and GIF files of up to 15 MB are accepted. The cabinet makes photos smaller and removes their hidden
                data, such as the place where they were taken. You can save the post once all photos are uploaded.
            </p>
            <h2>Tables</h2>
            <p>
                <Ui>Table</Ui> adds a table of three rows and three columns, with headings in the first row. While the cursor is in the
                table, you also see buttons that add and remove rows and columns. <Ui>Delete table</Ui> is next to them.
            </p>
            <Note>
                Text pasted from another program keeps only the formatting described here. Fonts, colors and images from other sites are not
                carried over.
            </Note>
            <Related topics={["news-editor", "news-list"]} />
        </>
    );
}
