import { Figure, Related, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "news-list" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Working with posts requires the “Manage news” permission. It covers the whole cabinet, not one organization. On the{" "}
                <Ui>News</Ui> page, click <Ui>Manage</Ui> to open the list of all posts, drafts included.
            </p>
            <Figure
                name="news-manage"
                alt="The authors' list of posts: titles with categories, status, publishing and editing dates, author and the “New post” button"
            />
            <p>
                Click a title to edit the post. The search looks in titles and summaries, and the <Ui>Title</Ui> and <Ui>Modified</Ui>{" "}
                column headings sort the list.
            </p>
            <h2>Drafts and published posts</h2>
            <Table caption="Statuses of a post" columns={["Status", "Who sees it", "How to change it"]}>
                <tr>
                    <th scope="row">Draft</th>
                    <td>Only people with the “Manage news” permission</td>
                    <td>
                        Open the post and click <Ui>Publish</Ui>
                    </td>
                </tr>
                <tr>
                    <th scope="row">Published</th>
                    <td>Every user of the cabinet</td>
                    <td>
                        Open the post and click <Ui>Unpublish</Ui>
                    </td>
                </tr>
            </Table>
            <p>
                An unpublished post becomes a draft again. Its text, comments and reactions are kept. If you publish it once more, it gets a
                new publishing date.
            </p>
            <h2>Pinning</h2>
            <p>
                To keep an important post at the top, open it, select <Ui>Pin to top</Ui> and save the changes. If several posts are pinned,
                the newer one is higher. Clear the check box when the post is no longer relevant.
            </p>
            <h2>Deleting</h2>
            <p>
                Open the post, click <Ui>Delete</Ui> and confirm. Its photos, comments and reactions are deleted with it.
            </p>
            <Warning>A deleted post cannot be restored. If you only want to hide it from readers, unpublish it.</Warning>
            <Related topics={["news-editor", "news-formatting"]} />
        </>
    );
}
