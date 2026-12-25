import { Note, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "profile-absence" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>Record a vacation or a business trip in advance, and documents won't stop: your substitute answers them.</p>

            <h2>Record an absence</h2>
            <Steps>
                <li>
                    In your profile, find the “Absence and substitute” card and click <Ui>Record an absence</Ui>.
                </li>
                <li>Enter the first and the last day.</li>
                <li>Choose a substitute — a person from your organization.</li>
                <li>
                    Click <Ui>Record</Ui>.
                </li>
            </Steps>
            <p>An administrator can do it for you on your card. An absence lasts up to 366 days.</p>
            <p>
                The substitute must be at work on those days. You can't choose somebody who has recorded an absence too. The substitute of
                your substitute doesn't act for you.
            </p>

            <h2>What a substitute can do</h2>
            <p>
                Documents waiting for you also reach the substitute, usually within a few minutes. For every action the substitute needs the
                same permissions as you.
            </p>
            <ul>
                <li>The substitute signs with their own key and their own taxpayer number. They don't need your key.</li>
                <li>The document page, the history and the signature sheet show who acted and for whom.</li>
                <li>You can still act too. The first action counts.</li>
            </ul>
            <Note>A person from another organization can't be a substitute.</Note>

            <h2>Come back earlier</h2>
            <p>
                Click <Ui>End</Ui> next to the absence. One that hasn't started yet can be cancelled with <Ui>Cancel</Ui>. What the
                substitute has done stays in force.
            </p>

            <Related topics={["documents-decide", "documents-sign", "documents-history"]} />
        </>
    );
}
