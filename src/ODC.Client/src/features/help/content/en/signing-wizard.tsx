import signingFilesImage from "@/features/help/images/en/signing-files.webp";
import { Figure, Note, Ref, Steps, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "signing-wizard" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                Open <Ui>Signing</Ui> in the menu. The <Ui>Sign</Ui> tab contains a three-step wizard. The top of the page shows which step
                you're on; you can return to a completed step with the <Ui>Back</Ui> button or by clicking its number.
            </p>
            <Figure src={signingFilesImage} alt="Signing files" caption="The “Signing” tool: sign any files on your computer." />
            <h2>Step 1. Files</h2>
            <Steps>
                <li>
                    Drag files into the <Ui>Drag files here or click to choose</Ui> area, or click it and select the files.
                </li>
                <li>
                    A list of files with their sizes appears below the area. Each file can be up to <strong>25 MB</strong>.
                </li>
                <li>
                    Click <Ui>Next</Ui>. The button is enabled only when at least one file is selected.
                </li>
            </Steps>
            <h2>Step 2. Parameters</h2>
            <Steps>
                <li>
                    Choose the <Ui>Signature format</Ui>. Formats unavailable for the selected files are disabled (for example, PAdES is
                    only for PDF; CAdES and ASiC-S are only for a single file).
                </li>
                <li>
                    For CAdES and XAdES, choose the <Ui>Signature type</Ui>: <Ui>Detached</Ui> (the signature file sits next to the
                    document) or <Ui>Enveloped</Ui> (the data is inside the signature).
                </li>
                <li>
                    Choose the <Ui>Signature level</Ui>. <strong>B-LT</strong> is recommended — it contains everything needed for
                    verification years later.
                </li>
                <li>
                    If you wish, tick <Ui>Keep a copy in the cabinet</Ui>. Without it neither the files nor the signature leave your device.
                    If a copy cannot be kept (the XAdES format, several files outside ASiC-E, files too large or not enough space), the
                    explanation <Ui>The copy will not be kept</Ui> appears below the box.
                </li>
                <li>
                    Click <Ui>Next</Ui>. How to choose a format — see “<Ref to="signing-formats">Signature formats and levels</Ref>”.
                </li>
            </Steps>
            <h2>Step 3. Key and signature</h2>
            <Steps>
                <li>
                    Check the summary at the top: which files, format and level will be used, and whether a copy is kept in the cabinet.
                </li>
                <li>
                    Key type — <Ui>File key</Ui>. Leave the provider set to <Ui>Detect automatically</Ui>.
                </li>
                <li>
                    Select the key file in the <Ui>Choose a key file</Ui> area.
                </li>
                <li>
                    Enter the <Ui>Key password</Ui> and click <Ui>Read key</Ui> (or press Enter). The password is cleared from the field
                    immediately.
                </li>
                <li>
                    The key owner card appears: full name, organization, position, individual tax number / EDRPOU code, provider,
                    certificate number and validity period. Make sure this is your key. You can choose a different key with the{" "}
                    <Ui>Another key</Ui> button.
                </li>
                <li>
                    Click <Ui>Sign</Ui>. The key is released from memory right after signing — before anything is sent to the server.
                </li>
                <li>
                    After successful signing, “File signed” appears with the format, level and time. Click <Ui>Download …</Ui> to save the
                    result. If you did not keep a copy in the cabinet, the signed file exists only on this device — download it right away.
                    To sign other files, click <Ui>Sign other files</Ui> — you'll need to read the key again.
                </li>
            </Steps>
            <h2>My signed files</h2>
            <p>
                If you ticked <Ui>Keep a copy in the cabinet</Ui>, after signing the browser sends the signature and the signed files to the
                server. The server verifies the signature just like a document's (whose certificate, whether it is valid, whether it signs
                exactly these files) and keeps only a signature it verified as yours; otherwise no copy is kept and the result shows why.
                Kept copies appear in the <Ui>My signed files</Ui> list below the tool marked <Ui>Verified by the server</Ui> with the
                signer's name. With a detached signature the files themselves are kept beside it. Copies kept earlier without a check are
                marked <Ui>Not verified by the server</Ui>. The space already used is shown above the list.
            </p>
            <p>
                Limits: at most 60 MB of files per signature (by default), up to 50 files (several files only in ASiC-E) and 500 MB per
                person. Only you see the copies. When you leave the organization (no position there remains), your copies are deleted after
                30 days (by default) unless you come back earlier.
            </p>
            <Note>
                If the space is used up or the copy could not be kept, the signing result shows a warning — download the file right away and
                delete the signed files you no longer need with the bin button. If the server is verifying many signatures at the moment,
                try again a little later.
            </Note>
        </>
    );
}
