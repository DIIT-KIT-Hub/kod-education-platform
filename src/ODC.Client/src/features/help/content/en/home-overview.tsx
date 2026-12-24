import { Figure, Ref, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "home-overview" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                This page opens after you sign in. To return to it from any section, click <Ui>Home</Ui> in the menu.
            </p>
            <Figure
                name="home"
                alt="The home page: a greeting, quick action buttons, figures, documents waiting for you and the latest news"
            />
            <p>You see only what you have permission for. If documents aren't open to you, the page shows only the news.</p>
            <h2>Documents waiting for you</h2>
            <p>
                The <Ui>Waiting for me</Ui> card shows up to five of the newest documents where it's your turn. They come from all your
                organizations. A mark next to a document shows what is asked of you: a signature, an approval or an acknowledgement. Click a
                document to open it.
            </p>
            <p>
                The <Ui>All documents</Ui> button shows the rest. If there are none, the card says “No documents are waiting for you”.
            </p>
            <p>
                Above the card are figures: how many documents are waiting for you, and how many you have created and signed. They are
                explained on the page <Ref to="home-indicators" />.
            </p>
            <h2>Quick actions</h2>
            <ul>
                <li>
                    <Ui>New document</Ui> opens the form for <Ref to="documents-create">creating a document</Ref>.
                </li>
                <li>
                    <Ui>Sign a file</Ui> opens the tool for <Ref to="signing-wizard">signing your own files</Ref>.
                </li>
            </ul>
            <h2>Latest news</h2>
            <p>
                Here are up to three posts of the cabinet: pinned ones first, then the newest. Click a post to read it, or <Ui>All news</Ui>{" "}
                to open the whole list.
            </p>
            <Related topics={["home-indicators", "documents-sign", "news-read"]} />
        </>
    );
}
