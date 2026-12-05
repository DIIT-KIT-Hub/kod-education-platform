import { Ui } from "@/features/help/components/Manual";

/**
 * The manual page "account-lockout" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                After <strong>5 wrong passwords</strong> from one device (network), sign-in to this account from it is slowed down: first
                you wait 30 seconds, then twice as long after every further mistake, up to 15 minutes. The sign-in page tells you how long
                to wait. On other devices you sign in as usual, so an outsider cannot lock you out by guessing your password. Only mass
                attempts from many places (30 within an hour) lock the account for <strong>15 minutes</strong>.
            </p>
            <p>
                After <strong>5 wrong codes</strong> in a row (authenticator or recovery codes), sign-in is temporarily blocked for{" "}
                <strong>15 minutes</strong>. A wrong current password when changing your password and wrong verification codes in the
                profile also count towards this limit.
            </p>
            <p>
                For security reasons, the sign-in page gives the same answer to any error: “Incorrect email or password. After several
                failed attempts, sign-in is temporarily blocked.” — so outsiders cannot find out whether an account exists. If you are sure
                of your password but cannot sign in, wait 15 minutes or try from another device.
            </p>
            <p>
                If your account has been <strong>blocked by an administrator</strong>, after entering the correct password you will see “The
                account is blocked. Contact your administrator.”
            </p>
            <p>
                An administrator can lift a temporary lockout earlier with the <Ui>Sign out all sessions</Ui> button on the user's page.
            </p>
        </>
    );
}
