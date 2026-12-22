import { Code, Kbd, Ref, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "documents-files" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <ul>
                <li>
                    <Ui>Download</Ui> in the “Document file” card — the original file without signatures.
                </li>
                <li>
                    <Ui>View</Ui> next to it, for a PDF — the file opens in the cabinet, without a download to your device. Before showing
                    it, the browser compares its SHA-256 with the registered one. Scroll the pages, type the number of the one you need or
                    change the zoom; on the keyboard use the arrows, <Kbd>Page Down</Kbd>, <Kbd>Home</Kbd> and <Kbd>End</Kbd>, and{" "}
                    <Kbd>Esc</Kbd> closes the viewer. Scripts in the file do not run, and links and form fields are not active. If a part of
                    a page could not be shown (a damaged image, the value of a field), the cabinet warns you and names the pages: download
                    the file and check them in your own program before signing. Download a password-protected file and other formats (DOCX,
                    XLSX, ODT) and open them in your own program.
                </li>
                <li>
                    <Ui>Document with all signatures</Ui> in the same card — one file that holds the document and every signature applied to
                    it (CAdES, PAdES, ASiC-E). Send this file to counterparties and verify it on the “Signature verification” page or at
                    czo.gov.ua.
                </li>
                <li>
                    <Ui>Version after this signature</Ui> in the “Signatures” card — the file as it was right after each signature (for
                    XAdES, each signer's <Ui>Signature file</Ui>). Files are named after the document: a signed PDF keeps the original name,
                    containers add their extension (<Code>contract.pdf.p7s</Code>, <Code>.asics</Code>, <Code>.asice</Code>, XAdES —{" "}
                    <Code>.xml</Code>).
                </li>
                <li>
                    To verify a signature, open <Ui>Sign a file</Ui> → <Ui>Verify</Ui> and add the signature file (for a detached signature,
                    together with the original). See “<Ref to="signing-verify">Verifying a signature</Ref>”.
                </li>
            </ul>
            <p>
                Documents and signatures are stored on the server without public access and are served only to users who are allowed to see
                the document.
            </p>
        </>
    );
}
