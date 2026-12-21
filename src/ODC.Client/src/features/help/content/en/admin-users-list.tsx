import adminUsersImage from "@/features/help/images/en/admin-users.webp";
import { Figure, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-list" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                <Ui>Administration</Ui> → <Ui>Users</Ui>. Self-registration is disabled — all accounts are created here or by import. The
                list shows the accounts of your organizations (an administrator of all organizations sees the whole cabinet).
            </p>
            <Figure src={adminUsersImage} alt="The user list" caption="Users: search, filters by status, unit and role, export." />
            <ul>
                <li>
                    Search by full name or email; filters: status (<Ui>All statuses</Ui> / <Ui>Active</Ui> / <Ui>Blocked</Ui> /{" "}
                    <Ui>Awaiting activation</Ui>), <Ui>All units</Ui> (the selected unit together with all nested ones; select an
                    organization to see all of its people), <Ui>All roles</Ui>. <Ui>Clear filters</Ui> removes them together with the
                    search.
                </li>
                <li>
                    Columns: <strong>User</strong> (full name and email; click the name to open the card), <strong>Position</strong>{" "}
                    (primary position and unit; for people in several organizations — the position in your organization),{" "}
                    <strong>Status</strong>, <strong>Last sign-in</strong>.
                </li>
                <li>
                    Statuses: “Active”, “Blocked” (by an administrator), “Temporarily locked” (after failed sign-in attempts), “Awaiting
                    activation” — the user hasn't confirmed the email and chosen a password yet, and also “No 2FA” — the user hasn't set up
                    an authenticator yet.
                </li>
                <li>
                    At the top of the page are the <Ui>Import</Ui> and <Ui>New user</Ui> (a new account) buttons, and at the end of the row
                    of filters <Ui>Export XLSX</Ui> and <Ui>Export CSV</Ui>, which export the list with the current filters. You see each
                    button only if you have its permission.
                </li>
            </ul>
            <p>Without the “Manage users” permission, the user card opens read-only.</p>
        </>
    );
}
