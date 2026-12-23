import { Ref, Related, Table } from "@/features/help/components/Manual";

/**
 * The manual page "home-indicators" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>The figures on the home page count all your organizations together. Click a figure to see what it counts.</p>
            <Table caption="Figures on the home page" columns={["Figure", "What it counts", "What it opens"]}>
                <tr>
                    <th scope="row">Awaiting my signature</th>
                    <td>Documents where it's your turn to sign. The figure is highlighted when there are any.</td>
                    <td>The “Awaiting my signature” tab of the document registry.</td>
                </tr>
                <tr>
                    <th scope="row">My drafts</th>
                    <td>Documents you created that haven't been sent for signing yet.</td>
                    <td>The “Created by me” tab with the “Draft” status.</td>
                </tr>
                <tr>
                    <th scope="row">My documents being signed</th>
                    <td>Documents you created that are being signed now.</td>
                    <td>The “Created by me” tab with the “Being signed” status.</td>
                </tr>
                <tr>
                    <th scope="row">Signed this month</th>
                    <td>Documents you have signed since the first day of the month.</td>
                    <td>The “Signed by me” tab with the “This month” filter.</td>
                </tr>
                <tr>
                    <th scope="row">Files saved this month</th>
                    <td>
                        Your own signed files whose copies you have kept in the cabinet since the first day of the month. Files without a
                        copy aren't counted.
                    </td>
                    <td>The file signing page with the list “My signed files”.</td>
                </tr>
            </Table>
            <h2>Why the list is shorter than the figure</h2>
            <p>
                A list shows one organization, while a figure counts them all. The cabinet opens the current organization if it has
                something to show, otherwise another one that does. To see the rest,{" "}
                <Ref to="intro-organizations">switch to another organization</Ref>.
            </p>
            <h2>If a figure is missing</h2>
            <p>The figures are for people who have access to documents. Saved files also need the “Sign and verify files” permission.</p>
            <Related topics={["home-overview", "documents-list", "signing-wizard"]} />
        </>
    );
}
