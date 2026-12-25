import { Note, Ref, Related, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-counterparties" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                A counterparty is an organization or a person a document concerns: a party to a contract, the sender of a letter, a
                customer. The whole organization shares one directory, kept by{" "}
                <Ref to="documents-counterparties-directory">the staff in charge</Ref>.
            </p>

            <h2>Name a counterparty in a document</h2>
            <Steps>
                <li>
                    In the document form, find the field <Ui>Counterparties</Ui>.
                </li>
                <li>Type at least two characters of the name or the EDRPOU code.</li>
                <li>Choose a counterparty from the results. Add more if you need to: a document can have up to 10.</li>
            </Steps>
            <p>
                You can change the counterparties while the document is <Ref to="documents-edit">a draft or declined</Ref>. If the one you
                need is missing, ask whoever keeps the directory.
            </p>
            <Note>
                A counterparty gets no access to the document and is told nothing about it. To have a person sign the document, add them to{" "}
                <Ref to="documents-route">the route</Ref>.
            </Note>

            <h2>Find the documents with a counterparty</h2>
            <p>
                Open <Ui>Counterparties</Ui>, choose one and go to the tab <Ui>Documents</Ui>. The button <Ui>Archived</Ui> shows archived
                documents. You can also choose a counterparty in the <Ref to="documents-filters">register filters</Ref>.
            </p>
            <p>You see only the documents you may view.</p>

            <h2>What the card shows</h2>
            <p>
                The card has the counterparty's details, address and contacts. An EDRPOU code is shown in full, and of a person's taxpayer
                number only the last four digits. People from other organizations on the route do not see a document's counterparties.
            </p>

            <Related topics={["documents-create", "documents-filters", "documents-fields"]} />
        </>
    );
}
