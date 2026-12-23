import { Ref, Related, Steps, Tip, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "intro-about" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The Organizational Documents Cabinet, ODC for short, is where your organization creates, signs and keeps its documents
                electronically. It works in the browser on a computer, tablet or phone, so there's nothing to install.
            </p>
            <h2>What you can do</h2>
            <p>
                The sections open to you depend on <Ref to="intro-access">your role</Ref>. In the cabinet you:
            </p>
            <ul>
                <li>create orders, memos, contracts and other documents and send them for signing;</li>
                <li>sign documents electronically in the browser: the key file and its password never leave your device;</li>
                <li>sign your own files and verify other people's signatures;</li>
                <li>chat with colleagues;</li>
                <li>read and discuss the news of the cabinet;</li>
                <li>find units and employees in the structure of the organization;</li>
                <li>ask support a question.</li>
            </ul>
            <h2>Where to start</h2>
            <p>After your first sign-in, check your details:</p>
            <Steps>
                <li>
                    Open <Ui>Profile</Ui>. On a computer, click the card with your name at the bottom of the menu.
                </li>
                <li>Check your name, email and positions. If something is wrong, write to the administrator of your organization.</li>
                <li>Check your taxpayer ID. You can't sign documents without it.</li>
                <li>
                    If you like, add a passkey on the <Ui>Security</Ui> tab to sign in without a password and a code.
                </li>
                <li>
                    Open <Ui>Home</Ui> to see the documents waiting for your signature.
                </li>
            </Steps>
            <Tip>The manual has a search. Type what you want to do, for example “sign a document”, and choose a page from the list.</Tip>
            <Related topics={["intro-interface", "profile-overview", "home-overview", "documents-sign"]} />
        </>
    );
}
