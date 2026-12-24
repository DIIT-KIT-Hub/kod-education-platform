import { Note, Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-history" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                At the bottom of the <Ref to="documents-card">document's page</Ref> the <Ui>History</Ui> card shows what happened to the
                document, and the <Ui>Views</Ui> card shows who opened it.
            </p>

            <h2>History of a document</h2>
            <p>
                The newest events come first. Each one names the person who did it and the time in Kyiv. A long history is folded: click{" "}
                <Ui>Show the whole history</Ui>.
            </p>
            <Table caption="Who sees what in the history" columns={["Who you are", "Events you see"]}>
                <tr>
                    <th scope="row">The author, or an employee who can see the documents of the unit or organization</th>
                    <td>All: creation, changes of the details, file and route, sending, signatures, refusals, archiving.</td>
                </tr>
                <tr>
                    <th scope="row">A person on the route</th>
                    <td>Sending, signatures, refusals and completion since you were added to the route.</td>
                </tr>
            </Table>

            <h2>Who opened the document</h2>
            <p>
                Only the document's author and people who manage the organization's documents see the <Ui>Views</Ui> card. It shows when a
                person first and last opened the document and when they opened or downloaded a file. People on the route who haven't opened
                the document yet are listed separately.
            </p>
            <p>The author's own views aren't counted.</p>
            <Note>An opened document isn't necessarily a read one: the cabinet only knows that the page and the file were opened.</Note>

            <Related topics={["documents-card", "documents-comments", "documents-visibility"]} />
        </>
    );
}
