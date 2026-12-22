import adminUserEditImage from "@/features/help/images/en/admin-user-edit.webp";
import { Figure, Ref, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-edit" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                To open a card, click the user's name in the list. At the top are the full name, email and badges: “Active” / “Blocked”,
                “2FA enabled” / “2FA not set up”, “Awaiting activation” (the user hasn't chosen a password yet), “No photo”, “No taxpayer
                ID” (cannot sign documents).
            </p>
            <Figure src={adminUserEditImage} alt="A user card" caption="A user card: positions, permissions and account actions." />
            <h2>Positions</h2>
            <p>The role of a position defines permissions; the unit defines the scope of access to documents.</p>
            <Steps>
                <li>
                    Click <Ui>Add position</Ui>: an empty position appears below the existing ones.
                </li>
                <li>
                    Select a <Ui>Unit</Ui> and a <Ui>Role</Ui>, and enter the <Ui>Position title</Ui> (for example, “Chief accountant”; up
                    to 128 characters). The unit list contains only units of organizations you manage; positions in other organizations are
                    assigned by their administrators (see “<Ref to="admin-scope">Administration within organizations</Ref>”).
                </li>
                <li>
                    With several positions, choose <Ui>Primary</Ui> next to the main one (only one; if you remove the primary position, the
                    first of the others becomes primary). The primary position is shown in lists and signing routes; the others count as
                    secondary positions.
                </li>
                <li>
                    Remove an unneeded position with <Ui>Remove position</Ui>. The same “unit + role” pair cannot appear twice.
                </li>
                <li>
                    Click <Ui>Save changes</Ui> — “Changes saved”. The new permissions take effect for the user within 5 minutes at most,
                    without signing in again. If you took away a permission that applies to the whole cabinet (administering all
                    organizations, managing roles, news or requests), all of the user's sign-ins end. If you leave the page without saving
                    the changes, the cabinet asks “Leave without saving?”.
                </li>
            </Steps>
            <p>
                Without the “Manage roles” permission you can assign only roles whose permissions you all have yourself; the system
                administrator role is unavailable. Error: “You cannot assign the role “X” because it grants more permissions than you have.”
            </p>
            <h2>Taxpayer ID confirmation</h2>
            <p>
                The <Ui>Taxpayer ID confirmation</Ui> card shows whether and when the owner bound the taxpayer ID to their account by
                signing the cabinet's statement with their key. Until then their signatures are not accepted. The card is shown to whoever
                sees the number itself.
            </p>
            <p>
                The administrator of all organizations also sees <Ui>Other accounts with this taxpayer ID</Ui> there (with the date of
                confirmation, if any) and the <Ui>Show the signed statements</Ui> button: the text of each statement, the issuer and serial
                number of the certificate, and <Ui>Download the signature (.p7s)</Ui>. Every reading of the statements is recorded in the
                audit log. They find every account with a given number in the user list: the <Ui>Taxpayer ID</Ui> field next to the search.
            </p>
            <p>An account cannot be deleted — only blocked. This preserves the history of documents and signatures.</p>
        </>
    );
}
