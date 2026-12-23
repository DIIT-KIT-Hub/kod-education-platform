import { Figure, Kbd, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "news-read" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                In the menu, open <Ui>Communication</Ui> → <Ui>News</Ui>. The news is shared by the whole cabinet: every user reads it, and
                it is the same in every organization. The latest posts also appear on the home page, in the “Latest news” card.
            </p>
            <p>Pinned posts come first and are marked “Pinned”. The rest go from newest to oldest.</p>
            <Figure
                name="news-list"
                alt="The news page: category tabs, the search field and post cards with a title, summary, date and author"
            />
            <h2>Find a post</h2>
            <p>There are two ways to narrow the list:</p>
            <ul>
                <li>
                    A category tab shows posts on one topic only: “New features”, “Maintenance”, “Guides”, “Security”, “Legislation” or
                    “Announcements”.
                </li>
                <li>
                    The <Ui>Search news</Ui> field looks for words in titles and summaries. It does not search the text of the posts.
                </li>
            </ul>
            <p>
                If nothing is found, click <Ui>Clear filters</Ui> to see the full list again.
            </p>
            <h2>View photos</h2>
            <p>Click a photo in the text or in a gallery to open it full screen. From there you can go to any other photo of the post:</p>
            <ul>
                <li>
                    On a computer, use <Ui>Previous photo</Ui> and <Ui>Next photo</Ui> or the arrow keys.
                </li>
                <li>On a phone, swipe left or right.</li>
                <li>
                    To go back to the text, click <Ui>Close</Ui>, press <Kbd>Esc</Kbd> or click outside the photo.
                </li>
            </ul>
            <h2>If a post does not open</h2>
            <p>
                The message “Post not found” means the post was deleted or unpublished. <Ui>Back to news</Ui> returns you to the list.
            </p>
            <Related topics={["news-discussion", "notifications-kinds"]} />
        </>
    );
}
