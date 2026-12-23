import { Figure, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "structure-types" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open <Ui>Administration</Ui> → <Ui>Unit types</Ui>. All organizations share the catalog, so only an administrator of all
                organizations changes it. Other administrators choose types from it for their units.
            </p>
            <p>
                The catalog starts with general types such as “Department”, “Division” and “Service”. You can rename them or add your own:
                “Faculty department”, “Workshop”, “Ward”.
            </p>
            <Figure
                name="admin-unit-types"
                alt="The catalog of unit types: the name with its description and icon, the code, level and number of units"
                caption="The last column shows how many units have this type."
            />
            <h2>How to add or change a type</h2>
            <Steps>
                <li>
                    Click <Ui>New type</Ui> or the name of an existing type.
                </li>
                <li>
                    Fill in <Ui>Name</Ui> and <Ui>Code</Ui>. A code takes Latin letters, digits, “-” and “_”.
                </li>
                <li>
                    Choose an <Ui>Icon</Ui>. It will mark the type in the structure tree.
                </li>
                <li>
                    If the type is for organizations, tick <Ui>This is an organization</Ui>.
                </li>
                <li>
                    Click <Ui>Save</Ui>. The message “Unit type saved” appears.
                </li>
            </Steps>
            <p>
                The number in the <Ui>Order in lists</Ui> field sets the place of the type when someone chooses it for a unit.
            </p>
            <h2>What “This is an organization” changes</h2>
            <p>Only units with this mark can be at the top level of the structure. It also decides whose administrators manage the unit.</p>
            <p>
                That's why you can't set or clear the mark while any unit has this type. Units of suspended organizations count too. If you
                need the other setting, create a separate type.
            </p>
            <h2>How to delete a type</h2>
            <p>
                Open the type, click <Ui>Delete type</Ui> and confirm. If the button is unavailable, the type is still in use. Choose
                another type for those units first.
            </p>
            <Related topics={["structure-manage", "structure-organizations"]} />
        </>
    );
}
