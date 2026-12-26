import { Note, Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-filters" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Filters help you find documents in the <Ref to="documents-list">document list</Ref>, and an export saves what was found to a
                file.
            </p>

            <h2>Narrow the list down</h2>
            <ol>
                <li>Open the tab you need.</li>
                <li>
                    Click <Ui>Filters</Ui>. The fields stand in groups: the document, dates, people and units, related items.
                </li>
                <li>Fill in one or more fields. The list updates by itself.</li>
            </ol>
            <Table caption="Further filters of the document list" columns={["Filter", "Documents that stay"]}>
                <tr>
                    <th scope="row">Created: from and to</th>
                    <td>Created on these days, Kyiv time. Both days are included.</td>
                </tr>
                <tr>
                    <th scope="row">Unit</th>
                    <td>Documents of the unit and of all units under it.</td>
                </tr>
                <tr>
                    <th scope="row">Author</th>
                    <td>Documents this person created.</td>
                </tr>
                <tr>
                    <th scope="row">Person on the route</th>
                    <td>Documents this person has to sign or has already signed.</td>
                </tr>
                <tr>
                    <th scope="row">File</th>
                    <td>Documents kept in this file.</td>
                </tr>
                <tr>
                    <th scope="row">Tags</th>
                    <td>Documents that have all the tags you entered.</td>
                </tr>
            </Table>
            <p>
                To find a person, type at least two letters of their last or first name. The cabinet searches only among the people of the
                documents you can see.
            </p>

            <p>
                <Ui>Overdue</Ui> leaves the documents whose <Ref to="documents-deadlines">stage deadline</Ref> has passed: on the “Waiting
                for me” tab it is a button beside the search, on the others a check box among the filters. The <Ui>With my assignments</Ui>{" "}
                check box leaves those with an <Ref to="documents-resolutions">assignment</Ref> that waits for your report.
            </p>

            <h2>Remove filters</h2>
            <p>
                The active filters are shown above the list, with the number of documents found. Click a filter to remove only that one, or{" "}
                <Ui>Clear all</Ui> to remove them all together with the search.
            </p>

            <h2>Save the list to a file</h2>
            <p>
                Click <Ui>Export XLSX</Ui> for Excel or <Ui>Export CSV</Ui> for other programs. The file holds everything found on the tab,
                not only the current page: the number, title, type, status, author, unit, dates, participants, tags and custom fields. The
                documents themselves aren't in it.
            </p>
            <p>
                One file holds up to 10,000 documents. If there are more, narrow the list down, for example by dates, and save it in parts.
            </p>
            <Note>Every export is recorded in the audit log.</Note>

            <h2>If there are no filters or no export</h2>
            <p>
                In an organization where you only sign documents and don't work, you can filter by dates only. The export and the filters by
                people, units and tags are for the people who work there.
            </p>

            <Related topics={["documents-list", "documents-visibility", "documents-card"]} />
        </>
    );
}
