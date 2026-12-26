import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import {
    BookMarked,
    BookOpen,
    Briefcase,
    Building2,
    ChartNoAxesColumn,
    ClipboardCheck,
    ClipboardList,
    FileText,
    FolderArchive,
    Handshake,
    House,
    LifeBuoy,
    Mailbox,
    MessagesSquare,
    MessageCircle,
    Network,
    Newspaper,
    ScrollText,
    Shield,
    Signature,
    User,
    Webhook,
    type LucideIcon,
} from "lucide-react";
import { Duties, hasDuty, hasPermission, Permissions, type CurrentUser } from "@/shared/session/session";

/**
 * An entry of the main menu.
 */
export interface NavigationItem {
    /** The application route. */
    readonly to: string;
    /** The name. */
    readonly text: MessageDescriptor;
    /** The icon. */
    readonly icon: LucideIcon;
    /** The permissions that reveal the entry; empty means every signed-in user. */
    readonly permissions: readonly string[];
    /** The duty that reveals the entry to somebody without any of these permissions. */
    readonly duty?: string;
    /** Whether the entry is in the bottom tab bar of phones. */
    readonly tabBar: boolean;
}

/**
 * A section of the main menu: entries that belong together, folded under one heading.
 */
export interface NavigationGroup {
    /** A stable key. */
    readonly id: string;
    /** The heading. */
    readonly text: MessageDescriptor;
    /** The icon of the heading. */
    readonly icon: LucideIcon;
    /** The entries the user may see. */
    readonly items: readonly NavigationItem[];
}

/**
 * The main menu of a user: the home page and the sections.
 */
export interface Navigation {
    /** The home page (always first, outside the sections). */
    readonly home: NavigationItem;
    /** The sections with at least one entry, in their order. */
    readonly groups: readonly NavigationGroup[];
    /** Every entry in the menu order and the profile (the tab bar of phones takes its entries from here). */
    readonly items: readonly NavigationItem[];
}

/**
 * The permissions that open the administration (any of them).
 */
export const adminPermissions: readonly string[] = [
    Permissions.usersView,
    Permissions.usersImport,
    Permissions.usersExport,
    Permissions.rolesManage,
    Permissions.structureManage,
    Permissions.documentsTypes,
    Permissions.documentsJournals,
    Permissions.appealsManage,
    Permissions.newsManage,
    Permissions.auditView,
    Permissions.ticketsManage,
    Permissions.administrationAll,
];

/**
 * The home page.
 */
const home: NavigationItem = { to: "/", text: msg`Головна`, icon: House, permissions: [], tabBar: true };

/**
 * The profile: the user's card under the menu leads there, so only the tab bar of phones has an entry for it.
 */
const profile: NavigationItem = { to: "/profile", text: msg`Профіль`, icon: User, permissions: [], tabBar: true };

/**
 * The sections of the main menu in their order. The last one holds the manual alone, so it shows as a plain link.
 *
 * A label stays on one line of the panel, where a name of more than 18 characters is cut: the long names of pages are
 * shortened here (the context "menu" keeps their translations apart) and the pages keep theirs.
 */
const groups: readonly NavigationGroup[] = [
    {
        id: "work",
        text: msg`Документообіг`,
        icon: Briefcase,
        items: [
            { to: "/documents", text: msg`Документи`, icon: FileText, permissions: [Permissions.documentsView], tabBar: true },
            {
                to: "/documents/resolutions",
                text: msg`Доручення`,
                icon: ClipboardList,
                permissions: [Permissions.documentsView],
                tabBar: false,
            },
            {
                to: "/documents/control",
                text: msg({ message: "Контроль", context: "menu" }),
                icon: ClipboardCheck,
                permissions: [Permissions.documentsControl, Permissions.documentsManage],
                tabBar: false,
            },
            {
                to: "/documents/overview",
                text: msg({ message: "Огляд", context: "menu" }),
                icon: ChartNoAxesColumn,
                permissions: [Permissions.documentsManage],
                tabBar: false,
            },
            { to: "/contracts", text: msg`Договори`, icon: ScrollText, permissions: [Permissions.documentsView], tabBar: false },
            {
                to: "/documents/journals",
                text: msg({ message: "Журнали", context: "menu" }),
                icon: BookMarked,
                permissions: [Permissions.documentsRegister, Permissions.documentsManage],
                tabBar: false,
            },
            {
                to: "/counterparties",
                text: msg`Контрагенти`,
                icon: Handshake,
                permissions: [Permissions.documentsCreate, Permissions.counterpartiesManage],
                tabBar: false,
            },
            {
                to: "/case-files",
                text: msg`Справи`,
                icon: FolderArchive,
                permissions: [Permissions.documentsCaseFiles, Permissions.documentsDestroy],
                tabBar: false,
            },
            {
                to: "/appeals",
                text: msg({ message: "Звернення громадян", context: "menu" }),
                icon: Mailbox,
                permissions: [Permissions.appealsView, Permissions.appealsManage],
                duty: Duties.appeals,
                tabBar: false,
            },
            { to: "/signing", text: msg`Підписати файл`, icon: Signature, permissions: [Permissions.signingUse], tabBar: false },
        ],
    },
    {
        id: "communication",
        text: msg`Спілкування`,
        icon: MessageCircle,
        items: [
            { to: "/chats", text: msg`Чати`, icon: MessagesSquare, permissions: [Permissions.chatsUse], tabBar: true },
            { to: "/news", text: msg`Новини`, icon: Newspaper, permissions: [], tabBar: true },
            { to: "/requests", text: msg`Підтримка`, icon: LifeBuoy, permissions: [], tabBar: false },
        ],
    },
    {
        id: "organization",
        text: msg`Організація`,
        icon: Building2,
        items: [
            { to: "/structure", text: msg`Структура`, icon: Network, permissions: [Permissions.structureView], tabBar: false },
            {
                to: "/integrations",
                text: msg`Інтеграції`,
                icon: Webhook,
                permissions: [Permissions.integrationsUse, Permissions.integrationsManage, Permissions.usersManage],
                tabBar: false,
            },
            { to: "/admin", text: msg`Адміністрування`, icon: Shield, permissions: adminPermissions, tabBar: false },
        ],
    },
    {
        id: "personal",
        text: msg`Особисте`,
        icon: BookOpen,
        items: [{ to: "/help", text: msg`Довідка`, icon: BookOpen, permissions: [], tabBar: false }],
    },
];

/**
 * Checks whether a menu entry is the page at an address (the home page only exactly, others with their subpages).
 * @param to The route of the entry.
 * @param pathname The address.
 * @returns The answer.
 */
export function isCurrent(to: string, pathname: string): boolean {
    return to === "/" ? pathname === "/" : pathname === to || pathname.startsWith(`${to}/`);
}

/**
 * The main menu of a user: only the entries their permissions or duties reveal and the sections that keep any.
 * @param user The signed-in user.
 * @param duties The work they have in the organization that no permission tells of (the start context lists it).
 * @returns The menu.
 */
export function navigationFor(user: CurrentUser, duties: string[] = []): Navigation {
    const allowed = (item: NavigationItem) =>
        item.permissions.length === 0 ||
        item.permissions.some((permission) => hasPermission(user, permission)) ||
        (item.duty !== undefined && hasDuty({ duties }, item.duty));
    const visible = groups.map((group) => ({ ...group, items: group.items.filter(allowed) })).filter((group) => group.items.length > 0);
    return { home, groups: visible, items: [home, ...visible.flatMap((group) => group.items), profile] };
}
