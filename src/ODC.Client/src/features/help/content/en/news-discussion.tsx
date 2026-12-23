import { Figure, Kbd, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "news-discussion" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>The discussion is below the text of the post. Anyone who can read the post can react and comment.</p>
            <Figure
                name="news-article"
                alt="A post: the text, the row of reactions, comments with replies and the field for a new comment"
            />
            <h2>Reactions</h2>
            <p>
                Click <Ui>React</Ui> under a post or a comment and choose one of ten reactions. To join a reaction someone has already left,
                click it.
            </p>
            <p>
                You have one reaction for each post and each comment. Another one replaces it, and clicking the same one again removes it.
            </p>
            <h2>Write a comment</h2>
            <ul>
                <li>
                    To comment on the post, fill in <Ui>Write a comment</Ui> below the discussion and click <Ui>Send</Ui>.
                </li>
                <li>
                    To answer a person, click <Ui>Reply</Ui> under their comment. They get a notification that links to your reply.
                </li>
            </ul>
            <p>
                A comment can have up to 2,000 characters. <Kbd>Ctrl + Enter</Kbd> sends it from the keyboard.
            </p>
            <p>
                New comments from other people do not appear on their own. Click <Ui>Reload</Ui> above the discussion to see them.
            </p>
            <h2>Long discussions</h2>
            <p>
                The oldest comments come first. To start with others, choose “Newest” or “Best” in the <Ui>Comment order</Ui> list.
            </p>
            <p>
                You see the first five replies to a comment. <Ui>More replies</Ui> shows the rest, and <Ui>Continue this thread</Ui> opens a
                very deep branch. From there, <Ui>Back to all comments</Ui> returns to the whole discussion.
            </p>
            <h2>Edit or delete a comment</h2>
            <p>
                Your own comments have the <Ui>Edit</Ui> and <Ui>Delete</Ui> buttons. An edited comment is marked “(edited)”.
            </p>
            <p>
                If a deleted comment already has replies, “The comment was deleted.” takes its place and the replies stay. Only people with
                the “Manage news” permission can delete other people's comments.
            </p>
            <h2>If there is no comment field</h2>
            <p>“Comments on this post are turned off.” means the author of the post decided so. Reactions still work.</p>
            <Related topics={["news-read", "notifications-kinds"]} />
        </>
    );
}
