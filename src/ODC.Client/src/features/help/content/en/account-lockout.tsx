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
                attempts from many places (30 within an hour) lock sign-in for <strong>15 minutes</strong>, and only from new devices: a
                browser you have signed in with before remembers it and lets you through.
            </p>
            <p>
                After <strong>5 wrong codes</strong> in a row (authenticator or recovery codes), sign-in is temporarily locked for{" "}
                <strong>15 minutes</strong>. Every further mistake after a lockout locks it again, each time twice as long (30 minutes, an
                hour and so on, at most <strong>a day</strong>), until you sign in successfully or an administrator lifts the lockout. A
                wrong current password when changing your password and wrong verification codes in the profile also count towards this
                limit.
            </p>
            <p>
                You get an email “ODC sign-in temporarily locked” about every such lockout (at most once an hour). The authenticator code is
                asked for only after the right password, so if it was not you, someone may know your password: change it in the profile or
                ask an administrator to reset it.
            </p>
            <p>
                When the right password and a wrong code are entered in a browser you have never signed in from, an email comes after the
                first such mistake already (at most once a day).
            </p>
            <p>
                For security reasons, the sign-in page gives the same answer to any error: “Incorrect email or password. After several
                failed attempts, sign-in is temporarily locked.” — so outsiders cannot find out whether an account exists. If you are sure
                of your password but cannot sign in, wait 15 minutes or try from another device.
            </p>
            <p>
                If your account has been <strong>blocked by an administrator</strong>, after entering the correct password you will see
                “This account is blocked. Contact your administrator.”
            </p>
            <p>
                An administrator sees on the user's page until when the lockout lasts and how many wrong codes were entered in a row, and
                can lift it earlier with the <Ui>Sign out all sessions</Ui> button.
            </p>
        </>
    );
}
