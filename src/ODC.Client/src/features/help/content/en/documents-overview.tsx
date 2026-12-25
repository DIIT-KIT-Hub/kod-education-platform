import { Ref, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-overview" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The <Ui>Documents overview</Ui> page shows how the documents you manage are moving. In the menu it is
                <Ui>Overview</Ui> in the documents section.
            </p>

            <h2>What the top shows</h2>
            <ul>
                <li>
                    <Ui>On a route now</Ui>: documents still waiting for someone's decision.
                </li>
                <li>
                    <Ui>Overdue now</Ui>: those whose <Ref to="documents-deadlines">stage deadline</Ref> has passed.
                </li>
                <li>How many documents finished their route in the chosen period.</li>
            </ul>
            <p>Click one of the first two figures to open those documents in the document list.</p>

            <h2>How long a route takes</h2>
            <p>
                Choose a period: 30, 90 or 365 days. The time is counted from the last sending of a document to its completion. If the
                average is much longer than the typical time, a few documents took very long.
            </p>

            <h2>Where documents are stuck</h2>
            <p>
                The <Ui>Waiting the longest</Ui> table shows up to ten documents that have been on their stage the longest, and the people
                they wait for. Open a document to change its deadline.
            </p>
            <p>
                The <Ui>Overdue documents by person</Ui> table shows who the most overdue documents wait for. That person may need help or
                someone to stand in.
            </p>

            <h2>Search in document text</h2>
            <p>
                The <Ui>Search in document text</Ui> card shows how many files the cabinet can search and how many have no text layer or
                couldn't be read. Click <Ui>Reindex</Ui> to have the texts read again. You don't normally need to: new files are read
                automatically. Learn more about the search: <Ref to="documents-list" />.
            </p>

            <Related topics={["documents-deadlines", "documents-filters", "documents-visibility"]} />
        </>
    );
}
