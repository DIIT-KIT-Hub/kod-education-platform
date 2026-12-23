import { Figure, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "requests-new" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Write to support if something does not work, you lack access or you have an idea for improving the cabinet. Every user can
                create a request.
            </p>
            <Steps>
                <li>
                    In the menu, open <Ui>Communication</Ui> → <Ui>Support</Ui> and click <Ui>New request</Ui>.
                </li>
                <li>
                    Under <Ui>What is the request about?</Ui>, choose “Bug”, “Suggestion”, “Question”, “Access and permissions” or “Other”.
                </li>
                <li>
                    Fill in <Ui>Subject</Ui> and <Ui>Description</Ui>.
                </li>
                <li>
                    If needed, click <Ui>Attach files</Ui>.
                </li>
                <li>
                    Choose the <Ui>Priority</Ui>.
                </li>
                <li>
                    Click <Ui>Send request</Ui>.
                </li>
            </Steps>
            <p>The page of the request opens with its number. The people who handle requests get a notification.</p>
            <Figure name="requests-new" alt="The new request form: the choice of a category, the subject and the description" />
            <h2>What to write</h2>
            <p>A detailed description saves messages back and forth. If something does not work, include:</p>
            <ul>
                <li>what you were doing and on which page;</li>
                <li>what you expected and what happened instead;</li>
                <li>the exact text of the message, with the request code if it shows one.</li>
            </ul>
            <p>Do not include passwords or sign-in codes: support does not need them.</p>
            <h2>Files</h2>
            <p>
                Attach a screenshot or the document that caused the problem. A request can have up to 10 files, each up to 25 MB and all
                together up to 50 MB. The accepted types are the same as <Ref to="chats-write">in chats</Ref>.
            </p>
            <h2>Which priority to choose</h2>
            <p>
                “Normal” is chosen at first and is enough in most cases. Keep “Critical” for when work has stopped. Support can change the
                priority.
            </p>
            <Related topics={["requests-follow", "faq-support"]} />
        </>
    );
}
