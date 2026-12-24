import { Kbd, Note, Ref, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-comments" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                In the <Ui>Comments</Ui> card on the <Ref to="documents-card">document's page</Ref> you can ask the author a question or agree
                on changes. Comments don't change the document and aren't part of the signed file.
            </p>

            <h2>Write a comment</h2>
            <ol>
                <li>Open the document and type your text in the new comment field, up to 2,000 characters.</li>
                <li>
                    Click <Ui>Send</Ui> or press <Kbd>Ctrl</Kbd> + <Kbd>Enter</Kbd>.
                </li>
            </ol>
            <p>
                The document's author and the people on the route get a notification. New comments of other people appear when you return to
                the tab or click <Ui>Reload</Ui>.
            </p>

            <h2>Who sees comments</h2>
            <p>
                Everyone who <Ref to="documents-visibility">can see the document</Ref>. People on the route see only what was written after
                they were added.
            </p>

            <h2>Change or delete a comment</h2>
            <p>
                Your own comments have the <Ui>Edit</Ui> and <Ui>Delete</Ui> buttons. A changed comment is marked, and “The comment was
                deleted” stays in place of a deleted one. The document's author and people who manage documents can delete other people's
                comments.
            </p>

            <h2>If you can't write a comment</h2>
            <p>
                A draft has no comments: <Ref to="documents-author">send the document for signing</Ref> first. The comments of an archived
                document can only be read.
            </p>
            <Note>A comment isn't enough to decline to sign: click “Decline” and give the reason.</Note>

            <Related topics={["documents-card", "documents-reject", "notifications-kinds"]} />
        </>
    );
}
