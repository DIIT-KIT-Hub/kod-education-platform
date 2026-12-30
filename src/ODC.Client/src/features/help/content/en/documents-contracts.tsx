import { Note, Ref, Related, Steps, Table, Ui, Warning } from "@/features/help/components/Manual";

/**
 * The manual page "documents-contracts" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The register gathers the contracts among the documents you can see: the subject, the parties, the amount, the dates and the
                person responsible. The cabinet reminds people when a contract is about to end.
            </p>

            <h2>Fill in the contract terms</h2>
            <Steps>
                <li>
                    Create a document of the type <Ui>Contract</Ui> or of another type marked as a contract. Enter the parties as{" "}
                    <Ref to="documents-counterparties">counterparties</Ref>.
                </li>
                <li>
                    In the section <Ui>Contract terms</Ui> enter the subject. The other fields are optional, but without the last day in
                    force the cabinet cannot remind anyone of it.
                </li>
                <li>
                    If the contract renews itself, turn on <Ui>Renews automatically</Ui>. Enter for how many months and how many days of
                    notice are needed to stop the renewal.
                </li>
                <li>Save the draft or send the document.</li>
            </Steps>
            <p>
                The terms cannot be changed while the document is on its route. In a completed contract they are changed by whoever manages
                the document, with the button <Ui>Change terms</Ui> on the card. The earlier values stay in the list{" "}
                <Ui>Changes of terms</Ui>.
            </p>

            <h2>Find a contract</h2>
            <p>
                Open <Ui>Contracts</Ui> in the menu. You can narrow the list by status, end date, counterparty, person responsible, unit,
                amount, currency and disagreements. Under the filters the cabinet shows the total of the contracts in each currency
                separately.
            </p>
            <Table caption="Contract statuses" columns={["Status", "What it means"]}>
                <tr>
                    <th scope="row">Not concluded yet</th>
                    <td>The document is not completed yet</td>
                </tr>
                <tr>
                    <th scope="row">In force</th>
                    <td>The contract has not ended, or has no end date</td>
                </tr>
                <tr>
                    <th scope="row">Ending soon</th>
                    <td>The contract, or the time to give notice of non-renewal, is about to end</td>
                </tr>
                <tr>
                    <th scope="row">Expired</th>
                    <td>The last day in force has passed, and the contract does not renew itself</td>
                </tr>
                <tr>
                    <th scope="row">Terminated, Completed</th>
                    <td>Whoever manages the document marked the contract so</td>
                </tr>
                <tr>
                    <th scope="row">Annulled</th>
                    <td>The parties annulled the document of the contract</td>
                </tr>
            </Table>
            <p>
                The <Ui>Export</Ui> button saves what the filters leave to a file.
            </p>

            <h2>Carry over the changes of a supplementary agreement</h2>
            <Steps>
                <li>
                    Create the supplementary agreement as a document of its own and link it to the contract on its card: the link{" "}
                    <Ui>Supplementary agreement to</Ui>. For acts there is the link <Ui>Act of acceptance for</Ui>.
                </li>
                <li>
                    Once the same parties as those of the contract complete the agreement, its author or the person responsible sees the
                    button <Ui>Update contract terms</Ui>. Whoever manages the document sees it for every completed agreement.
                </li>
                <li>Enter the new amount, end date or other terms and save. The contract card shows which agreement they are based on.</li>
            </Steps>
            <Note>The cabinet does not read the terms from the file of the agreement and does not change them by itself.</Note>

            <h2>Settle disagreements</h2>
            <p>
                A party that does not agree with the terms draws up a protocol of disagreements. In the cabinet it is a document of its own
                linked to the contract. There is no built-in type for it, so an administrator adds one if you need it.
            </p>
            <Steps>
                <li>
                    On the contract card press <Ui>Create protocol of disagreements</Ui>. The cabinet fills in the title, the counterparties
                    and the route of the contract and links the documents.
                </li>
                <li>Add the file of the protocol, check the route and send the document.</li>
                <li>
                    Once the parties agree, sign this protocol, or press <Ui>Create settlement protocol</Ui> and sign the new one. The
                    disagreements are settled as soon as its route is completed.
                </li>
            </Steps>
            <p>
                You can also link an existing protocol yourself: the links <Ui>Protocol of disagreements to</Ui> and{" "}
                <Ui>Protocol settling disagreements on</Ui>. A declined protocol leaves the disagreements unsettled, an annulled one does
                not count.
            </p>
            <p>
                The card and the register mark the contract <Ui>Disagreements</Ui> or <Ui>Disagreements settled</Ui>. Whoever keeps the
                contract can add a short note, which the participants of the route do not see.
            </p>
            <Note>The cabinet counts only the protocols you can see, so another person may see a different mark.</Note>

            <h2>Reminders</h2>
            <p>
                The person responsible and the author are notified in advance: usually 60, 30 and 7 days before the contract ends or before
                the last day to give notice of non-renewal, and once more on that day. A contract that renews itself gets a new end date
                after its last day, and the changes of terms show it. If disagreements are unsettled, the reminder says so to those who can
                see the protocol. When neither the person responsible nor the author works in the organization any more, whoever manages its
                documents is notified.
            </p>

            <h2>Mark a contract as completed or terminated</h2>
            <p>
                When the obligations are fulfilled or the contract is terminated, whoever manages the document presses{" "}
                <Ui>Mark as completed</Ui> or <Ui>Mark as terminated</Ui> on the card. The reminders stop. If there are unsettled
                disagreements, the cabinet asks you to confirm.
            </p>
            <Warning>This cannot be undone, and the terms can no longer be changed afterwards.</Warning>

            <Related topics={["documents-counterparties", "documents-card", "documents-visibility", "notifications-kinds"]} />
        </>
    );
}
