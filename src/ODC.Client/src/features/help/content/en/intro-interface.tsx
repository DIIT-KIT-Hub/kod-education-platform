import { Bell, ChevronDown, ChevronLeft, Menu, Search } from "lucide-react";
import { Icon } from "@/shared/ui/Icon";
import { Figure, Ref, Ui } from "@/features/help/components/Manual";
import homeImage from "@/features/help/images/en/home.webp";
import sidebarImage from "@/features/help/images/en/sidebar.webp";

/**
 * The manual page "intro-interface" (English).
 * @returns The page content.
 */
export function Content() {
    return (
        <>
            <h2>Menu</h2>
            <Figure
                src={homeImage}
                alt="The home page of the cabinet with the menu on the left"
                caption="The home page: the menu on the left, documents waiting for you and the news in the middle."
            />
            <Figure
                src={sidebarImage}
                alt="The main menu of the cabinet"
                caption="The main menu: sections fold and unfold; your profile and sign-out are at the bottom."
            />
            <ul>
                <li>
                    <strong>On a computer</strong> (screens from 1024 px) the menu is always visible on the left. At the top are{" "}
                    <Ui>Home</Ui> and <Ui>Notifications</Ui> <Icon icon={Bell} />, then the sections: <Ui>Document workflow</Ui> (
                    <Ui>Documents</Ui>, <Ui>Sign a file</Ui>), <Ui>Communication</Ui> (<Ui>Chats</Ui>, <Ui>News</Ui>, <Ui>Support</Ui>),{" "}
                    <Ui>Organization</Ui> (<Ui>Structure</Ui>, <Ui>Administration</Ui>), followed by <Ui>Help</Ui>. One section is open at a
                    time — the one of the page you are viewing (on the home page, the first one); clicking the name of another section{" "}
                    <Icon icon={ChevronDown} /> opens it and folds the previous one. A number next to <Ui>Chats</Ui> shows unread messages
                    (next to the section name while it is folded). At the bottom are the card with your name, which opens your profile, and
                    the sign-out button. The round <Icon icon={ChevronLeft} /> button on the edge of the menu next to the logo collapses it
                    to a narrow bar of icons: the name appears on hover, and clicking the icon of a section opens its items there as well.
                    The same button expands the menu again; your choice is remembered in the browser.
                </li>
                <li>
                    <strong>At the top of every page</strong> is the bar of the current organization: its name, code and the switch to other
                    organizations (see “<Ref to="intro-organizations">Organizations: the switcher and work in several organizations</Ref>”).
                </li>
                <li>
                    <strong>On a phone</strong> there is a quick navigation bar at the bottom of the screen: <Ui>Home</Ui>,{" "}
                    <Ui>Documents</Ui>, <Ui>Chats</Ui>, <Ui>News</Ui>, <Ui>Profile</Ui>. The other items are in the <Icon icon={Menu} />{" "}
                    menu in the top-right corner.
                </li>
                <li>
                    <strong>On a tablet</strong> the menu opens with the <Icon icon={Menu} /> button in the top bar. On phones and tablets
                    the notification bell <Icon icon={Bell} /> is in the top bar.
                </li>
            </ul>
            <p>
                The menu shows only the sections you have access to. If an item is missing, you don't have the corresponding permission (see
                “<Ref to="intro-access">Roles and access</Ref>”).
            </p>
            <h2>Notifications</h2>
            <p>
                The number on the bell <Icon icon={Bell} /> is your unread notifications; it changes at once, without reloading the page.
                See “<Ref to="notifications-kinds">Notifications</Ref>” for details.
            </p>
            <h2>Language and theme</h2>
            <p>
                The interface language and the light or dark theme are chosen in your profile — see “
                <Ref to="profile-overview">My profile</Ref>”.
            </p>
            <h2>Notifications and confirmations</h2>
            <ul>
                <li>
                    Results of actions (for example, “Password changed”) appear as short notifications at the bottom of the screen and
                    disappear on their own.
                </li>
                <li>
                    Important actions (signing out, deleting, generating new recovery codes, etc.) are confirmed in a dialog: its button
                    names the action itself (for example, <Ui>Delete</Ui>), and <Ui>Cancel</Ui> closes the dialog without changes.
                </li>
                <li>
                    Before actions that affect security (changes to accounts and roles, importing users, managing organizations, removing a
                    passkey) the cabinet may open the dialog <Ui>Confirm that it is you</Ui>: enter a code from the authenticator app or use
                    a passkey. The confirmation lasts 10 minutes in this browser; a sign-in with a code or a passkey counts as one too.
                </li>
                <li>Form errors are shown in red under the corresponding field.</li>
            </ul>
            <h2>Tables</h2>
            <p>
                Lists (documents, news, users, the audit log) have search, filters, sorting by column headers and pagination with a choice
                of the number of rows per page (10, 20, 50 or 100; in the news feed — 12, 24, 48 or 96). Search runs as soon as you stop
                typing (or at once with Enter); drop-down filters apply as soon as you pick a value. On a phone, each table row becomes a
                separate card.
            </p>
            <h2>Dates and times</h2>
            <p>All dates are shown in Kyiv time, for example “25 Oct 2026, 14:05”. A dash “—” means there is no value.</p>

            <h2>This manual</h2>
            <p>
                The manual opens apart from the cabinet's menu: on the left — the chapters with their pages (on a phone — the{" "}
                <Icon icon={Menu} /> <Ui>Help contents</Ui> button at the top), beside the text — “On this page” with the subheadings (on
                phones and tablets, a folded panel above the text of a longer page), at the bottom — the previous and next pages.{" "}
                <Icon icon={Search} /> <Ui>Search the help…</Ui> (or Ctrl + K) searches the titles, subheadings and text of every page; if
                nothing is found, you can <Ui>Create a request</Ui> right there. Pages of features you have no permission for carry a lock
                but stay readable. The address of a page is a direct link you can share with a colleague. <Ui>Back to the cabinet</Ui> opens
                the page you came from.
            </p>
        </>
    );
}
