import { Code, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-export" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <ul>
                <li>
                    In the user list, the <Ui>Export XLSX</Ui> / <Ui>Export CSV</Ui> buttons at the end of the row of filters export users{" "}
                    <strong>with the current filters applied</strong> (search, status, unit, role; for an administrator of all
                    organizations, the taxpayer ID too).
                </li>
                <li>
                    The <Ui>XLSX</Ui> and <Ui>CSV</Ui> buttons in the “Export” card on the import page export <strong>all</strong> users of
                    your organizations.
                </li>
            </ul>
            <p>
                Only positions in your organizations are exported — so the export can be imported back without errors about other
                organizations' units.
            </p>
            <p>
                The format matches the import (the same 10 columns, each position on a separate row, status “активний” / “заблокований”).
                The taxpayer ID column stays empty, and passwords are not exported. So you can edit the export and import it back for bulk
                changes. The file name is <Code>users-YYYYMMDD-HHMM.xlsx</Code> or <Code>.csv</Code> (CSV uses the “;” delimiter and opens
                in Excel without any setup).
            </p>
        </>
    );
}
