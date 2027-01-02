import { Note, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-deals" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A deal keeps everything about a matter shared with another party in one place: documents, discussion, people and a timeline.
                People of other organizations can take part too.
            </p>

            <h2>Create a deal</h2>
            <Steps>
                <li>
                    Open <Ui>Deals</Ui> in the menu and press <Ui>New deal</Ui>.
                </li>
                <li>
                    Enter a name. Add a description and counterparties if you need them. Every member sees the name and the description;
                    only employees see the counterparties.
                </li>
                <li>
                    Press <Ui>Create deal</Ui>. You become its lead, and the chat of the deal appears at once.
                </li>
            </Steps>
            <Note>Deals are created by people whom the administrator allowed to manage deals.</Note>

            <h2>Add members</h2>
            <p>
                On the tab <Ui>Members</Ui> press <Ui>Add members</Ui>. Look for a colleague by surname, and for a person of another
                organization by their whole e-mail address: they must already work in the cabinet. Adding people also takes the right to
                create documents.
            </p>
            <Table caption="Who can do what in a deal" columns={["Role", "What they can do"]}>
                <tr>
                    <th scope="row">Member</th>
                    <td>Reads the documents of the deal, writes in the chat, offers files, can leave the deal</td>
                </tr>
                <tr>
                    <th scope="row">Lead</th>
                    <td>Also adds documents and people, decides on files, changes and closes the deal</td>
                </tr>
            </Table>
            <p>Only an employee of the organization can be a lead. A deal must always keep at least one lead.</p>

            <h2>Add documents</h2>
            <p>
                On the tab <Ui>Documents</Ui> press <Ui>Add a document</Ui> and find it by title or number. Members can read the document as
                soon as it is sent along its route. They see a draft only when you choose <Ui>Show draft</Ui>.
            </p>
            <Warning>
                A document of a deal is open for reading to all its members, including those of other organizations, with all its annexes.
                Check who the members are before you add it.
            </Warning>
            <p>
                A deal only lets people read. For a person to sign or approve a document, add them to its{" "}
                <Ref to="documents-route">route</Ref>.
            </p>

            <h2>Offer a file or decide on one</h2>
            <p>
                A member who does not create documents in your organization can hand over a file with the button <Ui>Offer file</Ui>. Only
                the person who offered it and the leads see it.
            </p>
            <Steps>
                <li>The lead downloads the file and checks it.</li>
                <li>
                    The button <Ui>Accept</Ui> makes a draft document of the lead from the file. Members see it once the lead shows or sends
                    it.
                </li>
                <li>
                    The button <Ui>Decline</Ui> deletes the file. The person who offered it sees the reason.
                </li>
            </Steps>
            <p>The cabinet deletes a file nobody decided on within 30 days.</p>

            <h2>Discuss and follow the events</h2>
            <p>
                The tab <Ui>Discussion</Ui> is the chat of the deal; it is among your chats too. The tab <Ui>Timeline</Ui> shows who added
                people and documents, signed them and decided on files, and when. Employees of the organization can save it to a file with
                the button <Ui>Export</Ui>. Everyone sees the events since the day they were added.
            </p>

            <h2>Close the deal</h2>
            <p>
                After <Ui>Close deal</Ui> the documents and messages can only be read. You can <Ui>Move to archive</Ui> a closed deal:
                people of other organizations no longer see it then. The button <Ui>Reopen</Ui> brings everything back.
            </p>

            <Related topics={["documents-visibility", "documents-route", "documents-contracts", "notifications-kinds"]} />
        </>
    );
}
