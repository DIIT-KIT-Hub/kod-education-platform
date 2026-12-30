import { Code, Figure, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "admin-import" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                An import creates new accounts and updates existing ones: the cabinet recognizes a person by their email. Open{" "}
                <Ui>Administration</Ui> → <Ui>Users</Ui> and click <Ui>Import</Ui>.
            </p>
            <h2>Import a file</h2>
            <Steps>
                <li>
                    In the “Template” card, download the sample as <Ui>XLSX</Ui> or <Ui>CSV</Ui>.
                </li>
                <li>Replace the example rows with your employees' data.</li>
                <li>
                    Drag the file into the “Choose a file” card and click <Ui>Check</Ui>.
                </li>
                <li>Read the report. If it lists errors, correct them in the file and check it again.</li>
                <li>
                    Click <Ui>Import</Ui>.
                </li>
            </Steps>
            <p>
                The check changes nothing: it only shows how many accounts will be created and updated. The import button appears once there
                are no errors. You can close the page: the import waits for a day in <Ref to="exchange">Files and imports</Ref>.
            </p>
            <Figure
                name="admin-import"
                alt="The import page: the card for choosing a file with the check button, and the template in two formats"
            />
            <p>
                After the import, new employees get invitation emails. If the cabinet sends no email, ask them to click <Ui>Activate</Ui> on
                the sign-in page.
            </p>
            <h2>File columns</h2>
            <p>
                The first row of the file holds the column names. Keep the Ukrainian names from the template; their order and letter case
                don't matter.
            </p>
            <Table caption="Columns of the import file" columns={["Column", "Required?", "What to enter", "Example"]}>
                <tr>
                    <th scope="row">Email</th>
                    <td>Yes</td>
                    <td>The email the person signs in with.</td>
                    <td>
                        <Code>olena.koval@example.com</Code>
                    </td>
                </tr>
                <tr>
                    <th scope="row">Прізвище</th>
                    <td>Yes</td>
                    <td>Last name.</td>
                    <td>Коваль</td>
                </tr>
                <tr>
                    <th scope="row">Ім'я</th>
                    <td>Yes</td>
                    <td>First name.</td>
                    <td>Олена</td>
                </tr>
                <tr>
                    <th scope="row">По батькові</th>
                    <td>No</td>
                    <td>Middle name. An empty cell erases the current value.</td>
                    <td>Петрівна</td>
                </tr>
                <tr>
                    <th scope="row">Телефон</th>
                    <td>No</td>
                    <td>Phone number in the international format. An empty cell keeps the current one.</td>
                    <td>
                        <Code>+380501234567</Code>
                    </td>
                </tr>
                <tr>
                    <th scope="row">Код підрозділу</th>
                    <td>For a position</td>
                    <td>
                        The unit code from the <Ref to="structure-unit">unit's page</Ref>.
                    </td>
                    <td>
                        <Code>SALES</Code>
                    </td>
                </tr>
                <tr>
                    <th scope="row">Код ролі</th>
                    <td>For a position</td>
                    <td>A role code from the “Role codes” list in the “Template” card.</td>
                    <td>
                        <Code>head-of-unit</Code>
                    </td>
                </tr>
                <tr>
                    <th scope="row">Посада</th>
                    <td>No</td>
                    <td>Position title.</td>
                    <td>Начальник відділу продажу</td>
                </tr>
                <tr>
                    <th scope="row">Статус</th>
                    <td>No</td>
                    <td>“заблокований” or “blocked” to close the access. An empty cell means an active account.</td>
                    <td>активний</td>
                </tr>
                <tr>
                    <th scope="row">РНОКПП</th>
                    <td>No</td>
                    <td>Taxpayer ID, 10 digits. An empty cell keeps the current number.</td>
                    <td>
                        <Code>1234567899</Code>
                    </td>
                </tr>
            </Table>
            <h2>How existing people are updated</h2>
            <ul>
                <li>
                    To give a person several positions, add several rows with the same email. The position in the first row becomes the
                    primary one.
                </li>
                <li>
                    Positions in the file replace all of the person's previous positions. If the file has none, the positions stay as they
                    are.
                </li>
                <li>The cabinet takes the personal data and status from the person's first row.</li>
                <li>People blocked through the file lose access within seconds.</li>
            </ul>
            <Warning>
                An empty “Статус” (status) cell unblocks a blocked user. Keep “заблокований” in it if the access must stay closed.
            </Warning>
            <h2>File requirements</h2>
            <ul>
                <li>XLSX or CSV format, up to 5 MB and up to 10,000 rows;</li>
                <li>in an XLSX workbook, the data is on the first sheet and there are no formulas;</li>
                <li>a CSV file is saved in the UTF-8 encoding.</li>
            </ul>
            <p>The cabinet accepts up to 20 files an hour from one person, checks included.</p>
            <h2>Errors in rows</h2>
            <Table caption="Errors in the rows of an import file" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“No unit with the code… was found.”, “No role with the code… was found.”</th>
                    <td>Compare the code with the structure or the “Role codes” list.</td>
                </tr>
                <tr>
                    <th scope="row">“Specify the unit code and the role code…”</th>
                    <td>Fill in both codes: a new person must have a position.</td>
                </tr>
                <tr>
                    <th scope="row">“The unit… belongs to an organization you don't manage…”</th>
                    <td>
                        Remove the row: you assign positions only <Ref to="admin-scope">in your organizations</Ref>.
                    </td>
                </tr>
                <tr>
                    <th scope="row">“You cannot assign the role…”</th>
                    <td>Choose a role that grants no more permissions than you have.</td>
                </tr>
                <tr>
                    <th scope="row">“This address cannot be used…”</th>
                    <td>Check the address. If it is right, ask the platform administrator.</td>
                </tr>
                <tr>
                    <th scope="row">“An account with this email already exists and has positions in organizations you don't manage…”</th>
                    <td>Remove the row and ask the platform administrator.</td>
                </tr>
                <tr>
                    <th scope="row">“The import does not change your own account…”</th>
                    <td>Remove your own row. Change your positions on the card.</td>
                </tr>
                <tr>
                    <th scope="row">“This taxpayer ID is already given in another row of the file.”</th>
                    <td>Check the number: two people can't share one.</td>
                </tr>
            </Table>
            <Related topics={["exchange", "admin-export", "account-activation", "admin-users-create", "roles-system"]} />
        </>
    );
}
