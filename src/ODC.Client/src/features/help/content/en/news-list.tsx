import newsManageImage from "@/features/help/images/en/news-manage.webp";
import { Figure, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "news-list" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                In the news feed, click <Ui>Manage</Ui> (or <Ui>Administration</Ui> → <Ui>News</Ui>). Here you see all the posts of the
                cabinet, including drafts — only people with the “Manage news” permission can see them. The permission applies to the whole
                cabinet: a published post is seen by every user in every organization.
            </p>
            <Figure src={newsManageImage} alt="Managing the news" caption="Managing the news: drafts, published and pinned posts." />
            <ul>
                <li>Search — by title or summary.</li>
                <li>
                    Columns: <strong>Title</strong> (click it to edit the post; the category is below it), <strong>Status</strong> (“Draft”
                    / “Published”, “Pinned”), <strong>Published</strong>, <strong>Modified</strong>, <strong>Author</strong>.
                </li>
                <li>
                    <Ui>New post</Ui> — write a new one.
                </li>
            </ul>
        </>
    );
}
