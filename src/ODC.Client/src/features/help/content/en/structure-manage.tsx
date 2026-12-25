import { Figure, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "structure-manage" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open <Ui>Administration</Ui> → <Ui>Organizations and units</Ui>. The table shows the units of the current organization that
                you manage, inactive ones too.
            </p>
            <Figure
                name="admin-units"
                alt="The table of units: the name with the parent unit, the code, type, number of employees and status"
                caption="A name in the table opens the unit for changes."
            />
            <h2>How to create a unit</h2>
            <Steps>
                <li>
                    Click <Ui>New unit</Ui>. On a unit's page, the button is <Ui>Add unit</Ui>.
                </li>
                <li>
                    Fill in <Ui>Full name</Ui> and <Ui>Code</Ui>, and choose the <Ui>Type</Ui>.
                </li>
                <li>
                    In the <Ui>Parent unit</Ui> field, choose what the unit is part of.
                </li>
                <li>
                    Click <Ui>Save</Ui>. The message “Unit saved” appears.
                </li>
            </Steps>
            <p>
                Then assign employees to positions: <Ref to="admin-users-edit" />.
            </p>
            <h2>What to know about the fields</h2>
            <Table caption="The fields of a unit and their requirements" columns={["Field", "What to know"]}>
                <tr>
                    <th scope="row">Code</th>
                    <td>
                        Up to 32 characters: Latin letters, digits, “-” and “_”. A code can't repeat. User import files refer to it, so
                        don't change it without need.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Type</th>
                    <td>If the type is marked as an organization, you create a subsidiary organization within your own.</td>
                </tr>
                <tr>
                    <th scope="row">EDRPOU code</th>
                    <td>
                        Only organizations have it. The electronic seal can't be applied without it: the cabinet compares it with the code in
                        the seal's certificate. For a new top-level organization, enter it after the organization is created.
                    </td>
                </tr>
                <tr>
                    <th scope="row">Display order</th>
                    <td>Units of one level are sorted by this number, and units with the same number by name.</td>
                </tr>
            </Table>
            <h2>How to change or move a unit</h2>
            <p>
                Click the name in the table, change the fields and save. To move a unit, choose another <Ui>Parent unit</Ui>. Everything
                nested in it moves too.
            </p>
            <p>
                You can move a unit only within its organization. A top-level organization always stays at the top level. Only an
                administrator of all organizations changes its code.
            </p>
            <h2>How to close a unit</h2>
            <p>
                A unit can't be deleted, because the document history needs it. Clear the <Ui>Active</Ui> checkbox and save. The unit leaves
                the structure tree but stays in this table.
            </p>
            <h2>If the changes aren't saved</h2>
            <Table caption="Messages when a unit is being saved" columns={["Message", "What to do"]}>
                <tr>
                    <th scope="row">“A unit with the code “…” already exists.”</th>
                    <td>Enter another code. This one may belong to an inactive unit.</td>
                </tr>
                <tr>
                    <th scope="row">“Only organizations can be at the top level of the structure…”</th>
                    <td>Choose a parent unit.</td>
                </tr>
                <tr>
                    <th scope="row">“A unit cannot be nested inside itself.”</th>
                    <td>Choose a parent unit from another branch.</td>
                </tr>
            </Table>
            <Related topics={["structure-types", "admin-organizations", "admin-scope"]} />
        </>
    );
}
