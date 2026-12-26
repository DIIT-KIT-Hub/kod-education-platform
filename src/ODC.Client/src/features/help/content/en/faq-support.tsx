import { Ref, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "faq-support" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Look through the <Ref to="faq-common">common questions</Ref> first: the answer may already be there. If not, find out in the
                table who deals with your question.
            </p>

            <h2>Who helps with what</h2>
            <Table caption="Whom to contact about different questions" columns={["Question", "Whom to contact"]}>
                <tr>
                    <th scope="row">A new account, name, email address, position, taxpayer ID</th>
                    <td>HR or your organization's administrator</td>
                </tr>
                <tr>
                    <th scope="row">A forgotten password, a lost authenticator, a blocked account, a missing permission</th>
                    <td>Your organization's administrator</td>
                </tr>
                <tr>
                    <th scope="row">A document's content, its route, the reason it was declined</th>
                    <td>The document's author</td>
                </tr>
                <tr>
                    <th scope="row">A key file, its password, the expiry or blocking of a certificate</th>
                    <td>The provider that issued the key. The cabinet doesn't keep the key and can't restore it.</td>
                </tr>
                <tr>
                    <th scope="row">An error in the cabinet, a question or a suggestion</th>
                    <td>
                        <Ui>Support</Ui> in the cabinet: <Ref to="requests-new">create a request</Ref>
                    </td>
                </tr>
            </Table>
            <p>If you can't sign in, you can't create a request either. Write to or call your administrator.</p>

            <h2>What to write in a request</h2>
            <p>To get help sooner, include:</p>
            <ul>
                <li>what you were doing and what happened instead;</li>
                <li>the exact text of the message, or a screenshot;</li>
                <li>the “Request code for support”, if the message has one;</li>
                <li>when it happened;</li>
                <li>the document's number, if the problem is with a document;</li>
                <li>your browser and device, if a page doesn't work properly.</li>
            </ul>
            <p>Never send passwords, recovery codes or your key file. Nobody needs them to help you.</p>

            <Related topics={["requests-new", "requests-follow", "account-recovery", "signing-problems"]} />
        </>
    );
}
