import signingFilesImage from "@/features/help/images/en/signing-files.webp";
import { Code, Figure, Note, Ref, Steps, Ui } from "@/features/help/components/Manual";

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
            <p>
                Your <Ui>Taxpayer ID</Ui> and its state are always shown above the steps: <Ui>Confirmed</Ui>, <Ui>Not confirmed</Ui> or{" "}
                <Ui>Not entered</Ui>, with what to do about it. The signing window of a document shows the same.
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
                    In the list <Ui>Choose a signing format</Ui>, choose one of the signature formats. Only the formats available for the
                    selected files are shown (PAdES only for PDF; CAdES and ASiC-S only for a single file). The recommended <Ui>ASiC-E</Ui>{" "}
                    is chosen at first: the list marks it “(recommended)”, and the hint under the field says why — it is a unified format
                    supported in most European countries, and it signs several files at once.
                </li>
                <li>
                    Choose the <Ui>Signature algorithm</Ui>: <Ui>DSTU 4145 with DSTU 7564</Ui> (at first) or{" "}
                    <Ui>DSTU 4145 with GOST 34.311</Ui>. It applies to DSTU 4145 keys; ECDSA and RSA keys sign with their own algorithm.
                </li>
                <li>
                    Choose the <Ui>Signature type</Ui>: for CAdES and XAdES — <Ui>Signature and data in separate files (detached)</Ui> or{" "}
                    <Ui>Signature and data in one file (enveloped)</Ui>; for ASiC-E and ASiC-S — the signature inside the container,{" "}
                    <Ui>CAdES</Ui> or <Ui>XAdES</Ui>. PAdES has no type. In XAdES the enveloped type places the signature inside the XML
                    document itself, so it signs exactly one XML file: for another file or several files an explanation appears under the
                    field and <Ui>Next</Ui> is disabled — choose detached or another format.
                </li>
                <li>
                    Choose the <Ui>Signature format</Ui>. For CAdES, <Ui>CAdES-X Long – Long-term with full CA data for verification</Ui> is
                    chosen at first, for XAdES and PAdES B-LT (<Ui>XAdES-B-LT – full verification data are added</Ui>): they contain
                    everything needed for verification years later.
                </li>
                <li>
                    If you wish, tick <Ui>Keep a copy in the cabinet</Ui>. Without it neither the files nor the signature leave your device.
                    If a copy cannot be kept (several files outside XAdES or ASiC-E, files too large or not enough space), the explanation{" "}
                    <Ui>The copy will not be kept</Ui> appears below the box.
                </li>
                <li>
                    Click <Ui>Next</Ui>. What each option means — see “<Ref to="signing-formats">Signature formats and levels</Ref>”.
                </li>
            </Steps>
            <h2>Step 3. Key and signature</h2>
            <Steps>
                <li>
                    Check the summary at the top: which files, format, signature type, signature format and algorithm will be used, and
                    whether a copy is kept in the cabinet.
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
                    The key owner card appears: the full name, <Ui>Organization</Ui>, <Ui>Position</Ui>, <Ui>Taxpayer ID</Ui>,{" "}
                    <Ui>EDRPOU code</Ui>, <Ui>Provider</Ui>. Make sure this is your key. You can choose a different key with the{" "}
                    <Ui>Another key</Ui> button.
                </li>
                <li>
                    Below the owner's data is the <Ui>Certificates</Ui> list: every certificate of the key with its purpose (for example{" "}
                    <Ui>Digital signature (DSTU 4145)</Ui>, <Ui>Non-repudiation (DSTU 4145)</Ui>,{" "}
                    <Ui>Key agreement protocols (DSTU 4145)</Ui>), the file name <Code>EU-&lt;serial number&gt;.cer</Code> and its validity.
                    Click a certificate to download it: a certificate is public and holds nothing of the private key. The fold-out{" "}
                    <Ui>What is a certificate?</Ui> under the list explains what it is.
                </li>
                <li>
                    Click <Ui>Sign</Ui>. The key is released from memory right after signing — before anything is sent to the server. If you
                    ticked <Ui>Keep a copy in the cabinet</Ui> and your taxpayer ID is not confirmed yet, the same key confirms it first
                    (see “<Ref to="signing-how">How electronic signatures work in ODC</Ref>”).
                </li>
                <li>
                    After successful signing, “File signed” appears with the format, signature format and time, and below it the details of
                    every signature in the file and the verification report (see “<Ref to="signing-verify">Verifying a signature</Ref>”).
                    Click <Ui>Download the signed file</Ui> to save the result. If you did not keep a copy in the cabinet, the signed file
                    exists only on this device — download it right away. To sign other files, click <Ui>Sign other files</Ui> — you'll need
                    to read the key again.
                </li>
            </Steps>
            <h2>My signed files</h2>
            <p>
                If you ticked <Ui>Keep a copy in the cabinet</Ui>, after signing the browser sends the signature and the signed files to the
                server. The server verifies the signature just like a document's (whose certificate, whether it is valid, whether it signs
                exactly these files) and keeps only a signature it verified as yours; otherwise no copy is kept and the result shows why. A
                copy needs a taxpayer ID confirmed by a signature: if it could not be confirmed, the files are signed all the same and can
                be downloaded, but no copy is kept in the cabinet. Kept copies appear in the <Ui>My signed files</Ui> table below the tool
                marked <Ui>Verified</Ui> with the signer's name. A page shows 10 copies; you can change the number and the order. With a
                detached signature the files themselves are kept beside it. Copies kept earlier without a check are marked{" "}
                <Ui>Not verified</Ui>. The space already used is shown above the table.
            </p>
            <p>
                Limits: at most 60 MB of files per signature (by default), up to 50 files (several files only in ASiC-E) and 250 MB per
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
