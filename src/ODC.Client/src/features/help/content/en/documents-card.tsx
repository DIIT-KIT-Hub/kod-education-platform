import documentsCardImage from "@/features/help/images/en/documents-card.webp";
import { Figure, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-card" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                To open a document, click its title in the registry. At the top are the number, title, status and type, and on the right —
                the action buttons available to you right now.
            </p>
            <Figure
                src={documentsCardImage}
                alt="The card of a document in signing"
                caption="The document card: actions at the top, the file and the details on the left, the signing route on the right."
            />
            <ul>
                <li>
                    <strong>Document file</strong> — the file name, size and type, the <Ui>Download</Ui> button and, for a PDF, also{" "}
                    <Ui>View</Ui>, which opens the file right in the cabinet. Once there are signatures that gather in one file, “Document
                    with all signatures” appears below it with a button of its own.
                </li>
                <li>
                    <strong>Details</strong> — registration number, unit (a link to its page if you may view the structure), author, the
                    “Created”, “Sent for signing” and “Completed” or “Rejected” dates, and the description. Only what already exists is
                    shown. Unfold <Ui>Technical details</Ui> to see the signature format the author set and <strong>SHA-256</strong> — the
                    file's “fingerprint”, used to verify that the file hasn't been changed.
                </li>
                <li>
                    <strong>Signatures</strong> (once there is at least one) — a table of the signatures applied: the full name and taxpayer
                    ID / EDRPOU code from the certificate, the date, the signature format, level and type, the provider and the certificate
                    number. A page holds ten signatures; when there are more, page links appear below the table and a search by name or
                    number above it. The button at the end of a row downloads the <Ui>Signature file</Ui>, for PAdES the <Ui>Signed PDF</Ui>
                    , and for cumulative signatures the <Ui>Version after this signature</Ui>. “Verified” means that the server checked the
                    signature, the document and the qualified certificate. The server accepts only signatures it verified itself; “Not
                    verified” marks only signatures that old versions of the cabinet accepted without that check.
                </li>
                <li>
                    <strong>Annulled signatures</strong> (only when there are any) — signatures that stopped counting after the document
                    changed: who, when and why, with the <Ui>Signed version</Ui> (the document file signed then) and <Ui>Signature file</Ui>{" "}
                    buttons.
                </li>
                <li>
                    <strong>Earlier refusals</strong> (only when there are any) — who declined to sign the document, when and why, before
                    the author changed the route or sent it again.
                </li>
                <li>
                    <strong>Signing route</strong> — a timeline: each signer's full name, position and unit, status and decision date. The
                    steps are numbered only when the signers sign one after another. A long route is shown ten signers at a time, starting
                    from the one the document is with now, and you can find a person by last name.
                </li>
            </ul>
            <p>
                If it's your turn now, the hint “The document is awaiting your signature” appears at the top. If the document was rejected,
                “Document rejected” is there instead: who declined and why, and for the author also advice on what to do next. The author of
                a draft or rejected document sees the <Ui>Edit</Ui> button.
            </p>
            <p>
                If the document doesn't exist or you don't have access to it, you'll see “Document not found” with a{" "}
                <Ui>Back to documents</Ui> button.
            </p>
        </>
    );
}
