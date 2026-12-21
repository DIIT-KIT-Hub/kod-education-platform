import newsListImage from "@/features/help/images/en/news-list.webp";
import newsArticleImage from "@/features/help/images/en/news-article.webp";
import { Figure, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "news-read" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The news section holds the cabinet's own announcements: new features, updates and planned maintenance. The administrators of
                the cabinet write them, and every user reads the same news in every organization. Open <Ui>News</Ui> in the menu.
            </p>
            <Figure src={newsListImage} alt="The news feed" caption="The news feed with categories; pinned news come first." />
            <Figure src={newsArticleImage} alt="The page of a post" caption="The page of a post with reactions and the discussion." />
            <ul>
                <li>
                    Category tabs: <Ui>All</Ui>, “News”, “Announcement”, “Events”, “Training and development”, “Projects and achievements”.
                </li>
                <li>
                    The <Ui>Search news</Ui> field searches titles and summaries.
                </li>
                <li>
                    Cards show the cover image, category, the <Ui>Pinned</Ui> badge, title, summary, date, the author with a photo and the
                    numbers of views, reactions and comments. Pinned posts always come first, then from newest to oldest.
                </li>
                <li>There are 12 cards per page at first; you can change the number (12, 24, 48, 96).</li>
            </ul>
            <p>
                Click a card to open the post: title, date, number of views, cover image, author, summary and full text. The category is at
                the top, in the “News” → category path; click it to see the other posts of that category. Photos in the text and in
                galleries open full screen: browse with the arrow keys, the buttons or a swipe, close with <kbd>Esc</kbd>. The{" "}
                <Ui>All news</Ui> button returns to the feed. The latest news is also shown on the home page.
            </p>
            <p>A view is counted once per reader. If a post has been deleted or unpublished — “Post not found”.</p>
        </>
    );
}
