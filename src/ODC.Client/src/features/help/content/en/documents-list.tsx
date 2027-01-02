import { Figure, Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-list" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open <Ui>Document workflow</Ui> → <Ui>Documents</Ui>. To go to a document, click its title. The list shows the documents of
                the current organization that you're allowed to see.
            </p>
            <Figure
                name="documents-list"
                alt="The document list: tabs, a search field, filters, and rows with titles, numbers, statuses and how many participants have done their part."
                caption="A figure such as “2 / 3” in the “Done” column means that two out of three people have done their part of the route."
            />

            <h2>Tabs</h2>
            <p>The tabs sort documents by your part in them.</p>
            <Table caption="Tabs of the document list" columns={["Tab", "Documents on it"]}>
                <tr>
                    <th scope="row">Waiting for me</th>
                    <td>Documents that you need to sign, approve or read now. This tab opens first.</td>
                </tr>
                <tr>
                    <th scope="row">Created by me</th>
                    <td>Documents you're the author of, including drafts.</td>
                </tr>
                <tr>
                    <th scope="row">I'm on the route</th>
                    <td>Documents that have you on their route, even if you've already done your part.</td>
                </tr>
                <tr>
                    <th scope="row">Signed by me</th>
                    <td>Documents with your signature.</td>
                </tr>
                <tr>
                    <th scope="row">All accessible</th>
                    <td>All documents you're allowed to see, except archived ones.</td>
                </tr>
                <tr>
                    <th scope="row">Archive</th>
                    <td>Documents that were moved to the archive.</td>
                </tr>
            </Table>
            <p>
                Documents of other organizations aren't in the list. If one of them is waiting for you, a link above the list on the first
                tab says “Also waiting for you in another organization”.
            </p>

            <h2>Search and filters</h2>
            <p>
                Type part of the title or registration number in the search field. The list updates by itself. Filters help you narrow it
                down:
            </p>
            <ul>
                <li>by status — on every tab except “Waiting for me” and “Archive”;</li>
                <li>by document type — on every tab;</li>
                <li>by the current month — only on the “Signed by me” tab.</li>
            </ul>
            <p>
                Click <Ui>Filters</Ui> to choose the dates, the author, the unit and a person on the route. Learn more:{" "}
                <Ref to="documents-filters" />.
            </p>
            <p>
                To see the whole list again, click <Ui>Clear all</Ui>. This button clears the search too.
            </p>

            <h2>Search the text of documents</h2>
            <p>
                Type some words and turn on <Ui>Search in text</Ui>. The cabinet finds the documents whose files contain all these words and
                shows an excerpt with them under the title. Documents where the words occur more often come first, and among them those that
                have a word in the very form you typed.
            </p>
            <ul>
                <li>
                    The cabinet looks for a Ukrainian word in all of its forms: «договір» also finds «договору» and «договорами», and «діти»
                    finds «дітей».
                </li>
                <li>
                    Related words are different words: «договір» doesn't find «договірний». To search by the beginning of a word, put an
                    asterisk after it: «догов*».
                </li>
                <li>
                    Surnames, names, numbers and other words the dictionary doesn't have are matched by their beginning: «Шевч» finds
                    «Шевченко».
                </li>
                <li>
                    Words in quotes are matched exactly as typed and next to each other: «"на підставі наказу"». A phrase is found this way
                    within roughly the first fifty pages of a file.
                </li>
                <li>The search uses up to ten words and ignores letter case.</li>
                <li>A word in an annex finds the main document, and the excerpt says which annex it is in.</li>
                <li>
                    Text is read from PDF, DOCX, XLSX, ODT, ODS and TXT files. A scan is an image, so the cabinet finds words in it only if
                    text recognition is turned on on the server.
                </li>
                <li>
                    An excerpt from a scan is marked “Recognized from a scan”. Recognized text may contain mistakes, so check it against the
                    document itself.
                </li>
                <li>A new file becomes searchable within a few minutes. Only the beginning of a very long document is used.</li>
            </ul>
            <p>
                To see whether the text of a document can be searched, open its card: <Ui>Technical details</Ui> → <Ui>Text search</Ui>. In
                an organization where you only take part in a route and don't work, you can't search the text.
            </p>

            <h2>Order of the list</h2>
            <p>
                The newest documents come first. To sort the list differently, click a column heading, for example <Ui>Document</Ui>,{" "}
                <Ui>Number</Ui>, <Ui>Status</Ui> or <Ui>Created</Ui>. A second click reverses the order. On a phone the table is wider than
                the screen: swipe it sideways to see the other columns. How to change the width of a column and read a text that is cut is
                described on the page <Ref to="intro-interface" />.
            </p>

            <h2>If a document isn't in the list</h2>
            <p>Try these in turn:</p>
            <ul>
                <li>
                    Click <Ui>Search all available</Ui>. The button appears when a search on another tab finds nothing.
                </li>
                <li>
                    Open the <Ui>Archive</Ui> tab: archived documents aren't on the other tabs.
                </li>
                <li>
                    Switch to <Ref to="intro-organizations">another organization</Ref> if the document was created there.
                </li>
            </ul>
            <p>
                If the document isn't anywhere, you may not have access to it. Learn more: <Ref to="documents-visibility" />.
            </p>

            <Related topics={["documents-filters", "documents-lifecycle", "documents-card"]} />
        </>
    );
}
