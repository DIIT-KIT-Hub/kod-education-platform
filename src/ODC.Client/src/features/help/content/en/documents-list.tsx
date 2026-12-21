import documentsListImage from "@/features/help/images/en/documents-list.webp";
import { Figure, Ref, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-list" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open <Ui>Documents</Ui> in the menu. This is the registry of all documents you have access to.
            </p>
            <Figure
                src={documentsListImage}
                alt="The document registry with tabs and filters"
                caption="The document registry: tabs at the top, search and filters below."
            />
            <h2>Tabs</h2>
            <ul>
                <li>
                    <Ui>Awaiting my signature</Ui> — opens by default: documents where it is <strong>your turn</strong> to sign. If
                    documents also wait for your signature in another organization of yours, a line above the list names it and their number
                    and leads there.
                </li>
                <li>
                    <Ui>Created by me</Ui> — documents you are the author of.
                </li>
                <li>
                    <Ui>I'm on the route</Ui> — documents where you are a signer (whether or not you have already signed).
                </li>
                <li>
                    <Ui>Signed by me</Ui> — documents you have already signed. Open a document card from here to download the file together
                    with its signatures.
                </li>
                <li>
                    <Ui>All accessible</Ui> — all documents you are allowed to see (see “
                    <Ref to="documents-visibility">Whose documents you see</Ref>”).
                </li>
                <li>
                    <Ui>Archive</Ui> — documents moved to the archive. They are on no other tab; the status shown is the one the document
                    had before it was archived.
                </li>
            </ul>
            <h2>Search and filters</h2>
            <ul>
                <li>Search box — by title or registration number; the list updates as soon as you stop typing (or at once with Enter).</li>
                <li>
                    Status filter — <Ui>All statuses</Ui> or one of the statuses: “Draft”, “Being signed”, “Signed”, “Rejected”. The
                    “Awaiting my signature” and “Archive” tabs have no such filter.
                </li>
                <li>
                    Type filter — <Ui>All types</Ui> or: “Order”, “Directive”, “Memo”, “Application”, “Report”, “Minutes”, “Contract”,
                    “Certificate”, “Regulation / instruction”, “Letter”, “Act”, “Other document”.
                </li>
                <li>
                    On the “Signed by me” tab there is also a period: <Ui>All time</Ui> or <Ui>This month</Ui>. The ones signed this month
                    include archived documents.
                </li>
                <li>
                    Filters are applied as soon as you select them; <Ui>Clear filters</Ui> removes them together with the search.
                </li>
            </ul>
            <h2>Table columns</h2>
            <ul>
                <li>
                    <strong>Document</strong> — the title (click it to open the document), with the type and unit below it.
                </li>
                <li>
                    <strong>Number</strong> — the registration number.
                </li>
                <li>
                    <strong>Status</strong> — plus the <Ui>Your signature</Ui> badge if it's your turn now (not on the “Awaiting my
                    signature” tab, where every document is such).
                </li>
                <li>
                    <strong>Signatures</strong> — how many of the required signatures have been applied (for example, 2/3).
                </li>
                <li>
                    <strong>Author</strong>, <strong>Created</strong>.
                </li>
                <li>
                    <strong>Actions</strong> — the <Ui>Sign</Ui> button next to the documents that wait for your signature. The column is
                    absent when the list has none.
                </li>
            </ul>
            <p>
                Sort by clicking the “Document”, “Number”, “Status” and “Created” headers (clicking again reverses the order). By default,
                the newest documents are at the top. If nothing is found, you'll see “No documents found” with a suggestion to change the
                search or filters and the <Ui>Clear filters</Ui> button, and also <Ui>Search all available</Ui> if you searched on another
                tab. An empty tab says what will appear on it.
            </p>
        </>
    );
}
