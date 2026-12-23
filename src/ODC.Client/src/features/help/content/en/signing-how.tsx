import { Note, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-how" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                You sign in your own browser with a key file from a trust service provider. The key file and its password never leave your
                device.
            </p>

            <h2>Who gets what</h2>
            <Table caption="What the browser, the cabinet and the provider receive during signing" columns={["Who", "What they get"]}>
                <tr>
                    <th scope="row">Your browser</th>
                    <td>
                        The file, the key and the password. It forgets the key right after signing, so you choose the key again next time.
                    </td>
                </tr>
                <tr>
                    <th scope="row">The cabinet</th>
                    <td>The finished signature of a document. It gets your own files only if you keep a copy in the cabinet.</td>
                </tr>
                <tr>
                    <th scope="row">The provider</th>
                    <td>Requests about the certificate's validity and the exact time. The provider never sees the file itself.</td>
                </tr>
            </Table>

            <h2>Why the cabinet needs your taxpayer ID</h2>
            <p>
                The taxpayer ID (РНОКПП, the number of your taxpayer registration card) ties a signature to you. The cabinet accepts a
                document's signature only if the number in the key's certificate matches the one in your account. So nobody can sign a
                document for you with another key, not even a person with the same name.
            </p>
            <p>
                Your administrator enters the number on your card. The administrator of all organizations enters their own in the profile.
                Your <Ref to="profile-overview">profile</Ref> shows whether the number is entered and confirmed.
            </p>

            <h2>The statement before the first signature</h2>
            <p>
                Before your first document signature, or the first copy of a file kept in the cabinet, you confirm that the number is yours.
                You do it once, by signing a short statement with the same key. First{" "}
                <Ref to="profile-overview">confirm your email address</Ref> in the profile if you haven't yet.
            </p>
            <Steps>
                <li>
                    Choose the key and click <Ui>Sign</Ui>. The cabinet shows the window “Sign the taxpayer ID statement?”.
                </li>
                <li>Read the statement and check your taxpayer ID and email address in it.</li>
                <li>
                    Tick <Ui>I have read the statement and am signing exactly this text</Ui> and click <Ui>Sign the statement</Ui>.
                </li>
            </Steps>
            <p>
                The cabinet then goes on with the signing by itself, and your profile shows the status “Confirmed”. If an administrator
                changes your taxpayer ID, you sign the statement again.
            </p>
            <Note>One taxpayer ID can be confirmed in only one account of the cabinet.</Note>

            <h2>What the cabinet checks</h2>
            <p>
                The cabinet verifies every document signature once more on its side. It accepts the signature if the file is unchanged, the
                certificate is in force and qualified, and the taxpayer ID matches. Otherwise the document stays without your signature and
                you see the reason.
            </p>

            <Related topics={["signing-keys", "documents-sign", "signing-wizard", "signing-problems"]} />
        </>
    );
}
