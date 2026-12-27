import { Figure, Kbd, Ref, Related, Ui } from "@/features/help/components/Manual";

/**
 * The manual page "intro-interface" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <p>
                The menu shows only the sections open to you, so yours may differ from a colleague's. The reasons are on the page{" "}
                <Ref to="intro-access" />.
            </p>
            <h2>The menu on a computer</h2>
            <p>
                At the top of the menu are <Ui>Home</Ui> and <Ui>Notifications</Ui>. Below them are the sections, which open when you click
                them:
            </p>
            <ul>
                <li>
                    <Ui>Document workflow</Ui> — documents and file signing;
                </li>
                <li>
                    <Ui>Communication</Ui> — chats, news and support;
                </li>
                <li>
                    <Ui>Organization</Ui> — the structure and administration;
                </li>
                <li>
                    <Ui>Help</Ui> — these pages.
                </li>
            </ul>
            <p>
                Only one section is open at a time. The number next to the chats shows how many messages you haven't read. At the bottom are
                the card with your name, which opens your profile, and the <Ui>Sign out</Ui> button.
            </p>
            <Figure
                name="sidebar"
                alt="The main menu: the home page and notifications at the top, then the sections, the user's card and the sign-out button"
            />
            <p>
                To make more room for the page, click <Ui>Collapse menu</Ui> on the edge of the menu, next to the logo. Only the icons
                remain, and a name appears when you point at an icon.
            </p>
            <h2>The menu on a phone or tablet</h2>
            <p>
                On a phone, a bar at the bottom of the screen has what you need most: home, documents, chats, news and profile. The{" "}
                <Ui>Menu</Ui> button in the top bar opens the other sections. On a tablet, all sections are in this menu. The{" "}
                <Ui>Notifications</Ui> button is in the top bar too.
            </p>
            <h2>The current organization</h2>
            <p>
                The top of every page names the organization you are working in. If several are open to you, you can{" "}
                <Ref to="intro-organizations">switch to another one</Ref> there.
            </p>
            <h2>Lists and tables</h2>
            <p>Documents, users and other lists work the same way:</p>
            <ul>
                <li>the search starts as soon as you stop typing;</li>
                <li>
                    a filter applies as soon as you choose it; the less used ones are under <Ui>Filters</Ui>, and <Ui>Clear all</Ui> removes
                    all of them;
                </li>
                <li>to sort the rows, click the heading of a column; a second click reverses the order;</li>
                <li>a row that opens a document, a person or another record can be clicked anywhere, not only on its name;</li>
                <li>a long text in a cell is cut with an ellipsis: point at it or widen the column to read all of it;</li>
                <li>
                    to change the width of a column, drag the edge to the right of its heading; a double click on the edge fits the width to
                    the content;
                </li>
                <li>
                    from the keyboard, move to the edge with <Kbd>Tab</Kbd> and change the width with the left and right arrow keys;
                </li>
                <li>the cabinet remembers the width you chose until you reload the page or sign out;</li>
                <li>
                    the <Ui>Per page</Ui> field under the list changes the number of rows;
                </li>
                <li>on a phone the table is wider than the screen: swipe it sideways to see the other columns.</li>
            </ul>
            <h2>Messages and confirmations</h2>
            <p>
                The cabinet shows the result of an action in a short message at the bottom of the screen, which disappears by itself. An
                error in a form is described under its field.
            </p>
            <p>
                Before an important action, such as deleting or signing out, the cabinet asks you to confirm. The button in the dialog names
                the action, for example <Ui>Delete</Ui>. <Ui>Cancel</Ui> closes the dialog without changes.
            </p>
            <p>
                Before changes that affect security, the dialog “Confirm that it is you” appears. Enter a code from the authenticator app or
                use a passkey. For 10 minutes after that, or after you sign in, the cabinet doesn't ask again.
            </p>
            <h2>Language, appearance and time</h2>
            <p>
                You choose the language, theme and colors on the page <Ref to="profile-overview" />. Dates and times are always in Kyiv
                time. A dash “—” means there is no value.
            </p>
            <h2>How to use this manual</h2>
            <p>
                To find an answer, click <Ui>Search the help</Ui> or press <Kbd>Ctrl</Kbd> + <Kbd>K</Kbd>. A lock next to a page means that
                the action it describes needs a permission you don't have. You can still read the page.
            </p>
            <p>
                The <Ui>Back to the cabinet</Ui> button opens the page you came from.
            </p>
            <Related topics={["home-overview", "intro-organizations", "notifications-panel"]} />
        </>
    );
}
