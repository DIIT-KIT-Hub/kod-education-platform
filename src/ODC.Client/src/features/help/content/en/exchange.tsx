import { Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "exchange" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You can save almost every list of the cabinet to a file, and add users and counterparties from one. The cabinet prepares
                every file by itself and keeps it on the <Ui>Files and imports</Ui> page, in the “Organization” section of the menu.
            </p>

            <h2>Export a list</h2>
            <Steps>
                <li>Open the list and, if you need to, narrow it down with the filters.</li>
                <li>
                    Click <Ui>Export</Ui> and choose a format. You can close the page or go on working.
                </li>
                <li>
                    When the file is ready, a number appears beside <Ui>Files and imports</Ui> in the menu. Open that page.
                </li>
                <li>
                    Find the file marked “New” and click <Ui>Download</Ui>.
                </li>
            </Steps>
            <p>
                A short list is ready within seconds. The file holds everything found, not only the current page of the list. No file
                downloads by itself.
            </p>
            <Table caption="Which format to choose" columns={["Format", "What for", "Details"]}>
                <tr>
                    <th scope="row">Excel</th>
                    <td>For working with the data</td>
                    <td>You can sort, filter and sum up the columns.</td>
                </tr>
                <tr>
                    <th scope="row">PDF</th>
                    <td>For printing</td>
                    <td>
                        Finished pages with a heading and page numbers; they can't be edited. Columns that did not fit are named under the
                        table.
                    </td>
                </tr>
                <tr>
                    <th scope="row">CSV</th>
                    <td>For other programs</td>
                    <td>The data alone, without any design.</td>
                </tr>
            </Table>

            <h2>When there are very many records</h2>
            <p>
                The number of records is not limited. A large file takes longer and is prepared apart from the smaller ones, so the other
                exports don't wait for it. A notification tells you when a long one is ready.
            </p>
            <Table caption="How a large file is divided" columns={["Format", "When it is divided", "What you get"]}>
                <tr>
                    <th scope="row">Excel</th>
                    <td>More than 1,048,575 records</td>
                    <td>One workbook with several sheets; beyond three sheets, a ZIP archive with several workbooks.</td>
                </tr>
                <tr>
                    <th scope="row">PDF</th>
                    <td>More than 50,000 records</td>
                    <td>A ZIP archive with several files.</td>
                </tr>
                <tr>
                    <th scope="row">CSV</th>
                    <td>Never</td>
                    <td>One file.</td>
                </tr>
            </Table>

            <h2>Import a file</h2>
            <p>
                You can import <Ref to="admin-import">users</Ref> and <Ref to="documents-counterparties-directory">counterparties</Ref>. The
                steps are the same for both:
            </p>
            <Steps>
                <li>Download the template and fill it in.</li>
                <li>
                    Choose the file and click <Ui>Check</Ui>. Nothing changes in the cabinet yet.
                </li>
                <li>Read the report: how many records will be created, changed and left as they are.</li>
                <li>
                    Click <Ui>Import</Ui>. The button names the number of records.
                </li>
            </Steps>
            <p>
                You can close the page at any step. You will find the import on the <Ui>Import</Ui> tab of <Ui>Files and imports</Ui> and
                can go on from there.
            </p>

            <h2>If the file has errors</h2>
            <p>
                The cabinet saves nothing while the file has even one error. The report gives the row, the record and what to correct for
                each of them. To keep the list beside your own file, click <Ui>Download the errors (Excel)</Ui>. Correct the file, click{" "}
                <Ui>Choose another file</Ui> and check it again.
            </p>

            <h2>How long files are kept</h2>
            <ul>
                <li>a finished export: 3 days;</li>
                <li>a file you gave for an import: one day.</li>
            </ul>
            <p>
                The <Ui>Available until</Ui> column shows the exact time. An import you don't confirm within a day has to be started again.
                Only you see the files on this page.
            </p>
            <Note>
                The data in a file is as of the moment it was made. If your permissions have changed since, the finished file won't
                download: make it again.
            </Note>

            <Related topics={["documents-filters", "admin-import", "notifications-kinds"]} />
        </>
    );
}
