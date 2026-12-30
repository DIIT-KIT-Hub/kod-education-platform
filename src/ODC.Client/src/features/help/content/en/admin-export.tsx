import { Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-export" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You can export a filtered list or all users of the current organization at once. The file is good for checking data and for
                making many changes through an import.
            </p>
            <h2>A filtered list</h2>
            <Steps>
                <li>
                    Open <Ui>Administration</Ui> → <Ui>Users</Ui>.
                </li>
                <li>Find the people you need with the search or the status, unit, and role filters.</li>
                <li>
                    Click <Ui>Export</Ui> and choose a <Ref to="exchange">format</Ref>.
                </li>
            </Steps>
            <p>
                Download the finished file on the <Ui>Files and imports</Ui> page. To change the data and bring it back to the cabinet,
                choose Excel or CSV.
            </p>
            <h2>All users</h2>
            <p>
                On the import page, click <Ui>Export</Ui> in the “Export” card. The filters of the list don't affect this file.
            </p>
            <h2>What the file contains</h2>
            <ul>
                <li>
                    the same columns as an <Ref to="admin-import">import file</Ref>, with Ukrainian names;
                </li>
                <li>a separate row for each of the person's positions, the primary one first;</li>
                <li>only positions in the current organization and its subsidiaries;</li>
                <li>an empty “РНОКПП” (taxpayer ID) column: the cabinet doesn't export these numbers.</li>
            </ul>
            <p>
                The file has no passwords. Every export is recorded in the <Ref to="admin-audit">audit log</Ref>.
            </p>
            <h2>Change the file and bring it back</h2>
            <p>
                Correct the data in the file and <Ref to="admin-import">import</Ref> it. Don't delete rows with positions the person must
                keep: the import replaces all their positions with those in the file. The empty “РНОКПП” column doesn't erase saved numbers.
            </p>
            <Related topics={["admin-import", "exchange", "admin-users-list"]} />
        </>
    );
}
