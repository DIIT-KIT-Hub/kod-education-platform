import { Kbd, Note, Related, Table, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "chats-write" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                <Kbd>Enter</Kbd> sends the message, and <Kbd>Shift + Enter</Kbd> starts a new line. On a phone or tablet, <Kbd>Enter</Kbd>{" "}
                starts a new line and the <Ui>Send</Ui> button sends. A message can have up to 5,000 characters.
            </p>
            <p>
                While the other person is typing, you see “is typing…”. Text you have not sent waits in the field if you switch to another
                chat. It is lost when you reload the page or sign out.
            </p>
            <h2>Formatting</h2>
            <p>
                The <Ui>Formatting</Ui> button opens a panel with:
            </p>
            <ul>
                <li>bold, italic, underlined and strikethrough text;</li>
                <li>bulleted and numbered lists;</li>
                <li>quotes, code and links.</li>
            </ul>
            <p>
                While the panel is open, <Kbd>Enter</Kbd> starts a new line and <Kbd>Ctrl + Enter</Kbd> sends. <Ui>Hide formatting</Ui>{" "}
                closes the panel. Website addresses in the text become links on their own.
            </p>
            <h2>Files and photos</h2>
            <p>
                Click <Ui>Attach files</Ui> or drag files into the message field. <Kbd>Ctrl + V</Kbd> pastes a copied image.
            </p>
            <Table caption="Limits for files in chats" columns={["What", "Limit"]}>
                <tr>
                    <th scope="row">Number</th>
                    <td>Up to 10 files in a message</td>
                </tr>
                <tr>
                    <th scope="row">Size</th>
                    <td>Up to 25 MB each and 50 MB together</td>
                </tr>
                <tr>
                    <th scope="row">Documents</th>
                    <td>PDF, Word, Excel, PowerPoint, OpenDocument, RTF, TXT, CSV, MD, XML, JSON</td>
                </tr>
                <tr>
                    <th scope="row">Signed files and archives</th>
                    <td>P7S, ASiC-S, ASiC-E, ZIP, 7Z, RAR</td>
                </tr>
                <tr>
                    <th scope="row">Photos, audio and video</th>
                    <td>JPEG, PNG, WebP, AVIF, GIF, HEIC, MP3, M4A, WAV, MP4, MOV, WebM</td>
                </tr>
                <tr>
                    <th scope="row">Photo size in pixels</th>
                    <td>
                        JPEG and WebP up to 64 million pixels; PNG, AVIF, progressive JPEG and lossless WebP up to 25
                        million
                    </td>
                </tr>
            </Table>
            <p>
                The cabinet does not take a photo with more pixels and names it in the message “The image … is too large or too complex to
                process”. Make that photo smaller and add it again.
            </p>
            <p>Click a photo to enlarge it. Other files are downloaded to the reader's device.</p>
            <Note title="Where a photo was taken">
                The cabinet removes the location from JPEG, PNG, WebP and AVIF photos. HEIC photos and videos are sent unchanged, so they
                may still contain it.
            </Note>
            <h2>If a message was not sent</h2>
            <p>
                “Not sent” appears under it. Check your connection and click <Ui>Send again</Ui>: the message will not arrive twice. If you
                no longer need it, click <Ui>Remove</Ui>.
            </p>
            <p>
                When your space for files in chats is used up, the cabinet tells you. Delete messages with files you no longer need and try
                again.
            </p>
            <Related topics={["chats-actions", "chats-delete", "chats-privacy"]} />
        </>
    );
}
