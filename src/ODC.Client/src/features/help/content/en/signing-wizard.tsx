import { Figure, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-wizard" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Here you are the only one who signs. If several people must sign a file, <Ref to="documents-create">create a document</Ref>{" "}
                with a route. Anybody without an account can sign a file of their own: the link <Ui>Sign a file without an account</Ui> is
                on the sign-in page.
            </p>
            <Steps>
                <li>
                    Open <Ui>Document workflow</Ui> → <Ui>Sign a file</Ui>.
                </li>
                <li>
                    Drag files into the area on the page, or click it and choose them, then click <Ui>Next</Ui>. Each file can be up to 25
                    MB.
                </li>
                <li>
                    Choose a format and click <Ui>Next</Ui>. The recommended ASiC-E suits any files.
                </li>
                <li>
                    Choose the key file, enter its password and click <Ui>Read key</Ui>.
                </li>
                <li>
                    Check that the key is yours: the cabinet shows the name, the taxpayer ID and the provider. Click <Ui>Sign</Ui>.
                </li>
                <li>
                    Click <Ui>Download the signed file</Ui>.
                </li>
            </Steps>
            <p>
                After signing you see “File signed” with the format, level and time. If you didn't keep a copy, download the file right
                away: the cabinet doesn't have it.
            </p>
            <Figure
                name="signing-files"
                alt="The first step of signing files: the taxpayer ID strip, the three steps and the area for the files"
                caption="The strip above the steps shows whether your taxpayer ID is confirmed."
            />

            <h2>More settings</h2>
            <p>
                On the second step, unfold <Ui>More settings</Ui> only if the recipient has special requirements. It has these fields:
            </p>
            <ul>
                <li>
                    <Ui>Signature algorithm</Ui> — a choice for DSTU 4145 keys only, other keys have an algorithm of their own;
                </li>
                <li>
                    <Ui>Signature placement</Ui> — the signature apart from the data or in one file, for CAdES and XAdES;
                </li>
                <li>
                    <Ui>Signature format in the container</Ui> — CAdES or XAdES inside the archive, for ASiC-E and ASiC-S;
                </li>
                <li>
                    <Ui>Signature level</Ui> — decides how long the signature can be verified.
                </li>
            </ul>
            <p>
                How to choose: <Ref to="signing-formats" />.
            </p>

            <h2>A copy in the cabinet</h2>
            <p>
                Without a copy, the files never leave your device. To have them at hand later, tick <Ui>Keep a copy in the cabinet</Ui> on
                the second step. Your account needs a taxpayer ID (РНОКПП, the number of your taxpayer registration card) for that.
            </p>
            <p>
                Before the first copy the cabinet asks you to <Ref to="signing-how">sign the taxpayer ID statement</Ref>. If the copy can't
                be kept, the file is signed all the same and the cabinet explains why.
            </p>
            <p>
                The copies are under <Ui>My signed files</Ui> below the steps. Only you see them: download them again or delete those you
                don't need. The space is limited, and a line above the list shows how much is used.
            </p>
            <p>If you lose your last position in an organization, the copies kept there are deleted, usually after 30 days.</p>

            <Related topics={["signing-formats", "signing-keys", "signing-verify", "signing-problems"]} />
        </>
    );
}
