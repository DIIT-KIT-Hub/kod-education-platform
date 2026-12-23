import { Figure, Ref, Related, Steps, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "news-editor" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>Every user of the cabinet, in every organization, will see the post. Keep it as a draft until it is ready.</p>
            <Steps>
                <li>
                    On the <Ui>News</Ui> page, click <Ui>Manage</Ui>, then <Ui>New post</Ui>.
                </li>
                <li>
                    Fill in <Ui>Title</Ui> and <Ui>Summary</Ui>. The summary is the one or two sentences readers see on the news card.
                </li>
                <li>
                    Write the text. To add photos, tables and links, see <Ref to="news-formatting" />.
                </li>
                <li>
                    Choose the <Ui>Category</Ui>.
                </li>
                <li>
                    If you like, add a <Ui>Cover image</Ui>.
                </li>
                <li>
                    Click <Ui>Publish</Ui> or <Ui>Save draft</Ui>.
                </li>
            </Steps>
            <p>After saving, you return to the list of posts.</p>
            <Figure name="news-editor" alt="The post form: the title, the summary and the text editor with its toolbar" />
            <h2>Which category to choose</h2>
            <Table caption="News categories" columns={["Category", "What to write about"]}>
                <tr>
                    <th scope="row">New features</th>
                    <td>What is new or has changed in the cabinet</td>
                </tr>
                <tr>
                    <th scope="row">Maintenance</th>
                    <td>When the cabinet will be unavailable and why</td>
                </tr>
                <tr>
                    <th scope="row">Guides</th>
                    <td>How to do something</td>
                </tr>
                <tr>
                    <th scope="row">Security</th>
                    <td>Keys, passwords and signing in</td>
                </tr>
                <tr>
                    <th scope="row">Legislation</th>
                    <td>Changes in the rules on electronic documents and signatures</td>
                </tr>
                <tr>
                    <th scope="row">Announcements</th>
                    <td>Everything else</td>
                </tr>
            </Table>
            <h2>Cover image</h2>
            <p>
                Use a JPEG, PNG, WebP, AVIF or GIF image of up to 15 MB, ideally with a 16:9 ratio. The cabinet makes it smaller for you. If
                the cover could not be added, the post is still saved, and a message tells you why.
            </p>
            <h2>Comments</h2>
            <p>
                Readers can comment on a new post. To turn the discussion off, clear <Ui>Allow comments</Ui>. Reactions stay available.
            </p>
            <h2>Changes after publishing</h2>
            <p>
                Open the post from the list, correct it and click <Ui>Save changes</Ui>. Readers see the new version at once. The{" "}
                <Ui>View</Ui> button shows the post as readers see it and is available only for a published post.
            </p>
            <p>The link to the post stays the same even if you change the title.</p>
            <Related topics={["news-formatting", "news-list"]} />
        </>
    );
}
