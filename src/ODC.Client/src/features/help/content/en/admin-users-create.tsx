import adminUserNewImage from "@/features/help/images/en/admin-user-new.webp";
import { Figure, Ref, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "admin-users-create" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <Steps>
                <li>
                    Click <Ui>New user</Ui>.
                </li>
                <li>
                    Fill in “Personal data”: <Ui>Last name</Ui>, <Ui>First name</Ui> (required), <Ui>Middle name</Ui>, <Ui>Phone</Ui>,{" "}
                    <Ui>Taxpayer ID</Ui>, <Ui>Email (sign-in name)</Ui> (required, unique).
                </li>
                <li>
                    The <Ui>Taxpayer ID</Ui> (RNOKPP, 10 digits; the cabinet checks the last one, the check digit) is needed by everyone who
                    signs: the server accepts a person's signature only with a key whose certificate carries the same number, so a namesake
                    with another key cannot sign for them. Without it the person cannot sign documents, and the card shows the mark{" "}
                    <Ui>No taxpayer ID</Ui>. One taxpayer ID, one account: the number is finally bound to the person when, before their
                    first signature, they confirm it with their own key (the signing window does it by itself, see “
                    <Ref to="signing-how">How electronic signatures work in ODC</Ref>”). If the number is changed, the person has to confirm
                    it again.
                </li>
                <li>
                    The first position is already in the “Positions” card: choose the <Ui>Unit</Ui> and the <Ui>Role</Ui> and, if needed,
                    enter the <Ui>Position title</Ui>. The <Ui>Add position</Ui> button adds others (see “
                    <Ref to="admin-users-edit">Personal data and positions</Ref>”) — without a position the user won't have access to the
                    cabinet's sections.
                </li>
                <li>
                    Click <Ui>Create account</Ui> — “The account has been created. The user will get an invitation email and activate it.”
                </li>
            </Steps>
            <Figure
                src={adminUserNewImage}
                alt="The new user form"
                caption="A new user: the details, positions and roles. No password: the person chooses their own."
            />
            <p>
                The account is created <strong>without a password</strong>: administrators neither issue nor see passwords. An email “Your
                ODC account has been created” with an <Ui>Activate the account</Ui> button arrives at the given address. The user confirms
                the email with a one-time code, chooses their own password, links an authenticator and adds a photo (see “
                <Ref to="account-activation">Account activation</Ref>”). Until then, the user's page shows the “Awaiting activation” badge.
            </p>
            <p>
                If the email got lost, click <Ui>Send the invitation again</Ui> in the “Account security” card (see “
                <Ref to="admin-users-security">Account security: blocking, password, 2FA, sessions</Ref>”). The account can also be
                activated without the email — with the <Ui>Activate</Ui> button on the sign-in page.
            </p>
            <p>
                Possible errors: “A user with this email already exists.”, “Enter a full address, such as name@example.com.”, “Select a unit
                and a role for each position.”, “You can assign positions only in units of the organizations you manage.”, “Assign at least
                one position in a unit of your organization…”
            </p>
            <p>
                If you see “This address cannot be used…”, check that it is typed correctly. If it is, ask the platform administrator: they
                assign the position to a person who already has an account outside your organization. The number of such refusals a day is
                limited.
            </p>
        </>
    );
}
