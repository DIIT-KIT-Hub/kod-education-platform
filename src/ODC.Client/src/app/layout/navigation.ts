import { msg } from "@lingui/core/macro";
import type { MessageDescriptor } from "@lingui/core";
import {
    BookMarked,
    BookOpen,
    Briefcase,
    BriefcaseBusiness,
    Building2,
    ChartNoAxesColumn,
    ClipboardCheck,
    ClipboardList,
    FileText,
    FolderArchive,
    FolderSync,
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
    /** Whether a guest of the organization does not see the entry, whatever they may do. */
    readonly membersOnly?: boolean;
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
    /** Every entry in the menu order (the profile has none: the user's card leads there). */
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
const home: NavigationItem = { to: "/", text: msg`Головна`, icon: House, permissions: [] };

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
            { to: "/documents", text: msg`Документи`, icon: FileText, permissions: [Permissions.documentsView] },
            {
                to: "/documents/resolutions",
                text: msg`Доручення`,
                icon: ClipboardList,
                permissions: [Permissions.documentsView],
            },
            {
                to: "/documents/control",
                text: msg({ message: "Контроль", context: "menu" }),
                icon: ClipboardCheck,
                permissions: [Permissions.documentsControl, Permissions.documentsManage],
            },
            {
                to: "/documents/overview",
                text: msg({ message: "Огляд", context: "menu" }),
                icon: ChartNoAxesColumn,
                permissions: [Permissions.documentsManage],
            },
            { to: "/contracts", text: msg`Договори`, icon: ScrollText, permissions: [Permissions.documentsView] },
            {
                to: "/deals",
                text: msg`Угоди`,
                icon: BriefcaseBusiness,
                permissions: [Permissions.dealsManage],
                duty: Duties.deals,
            },
            {
                to: "/documents/journals",
                text: msg({ message: "Журнали", context: "menu" }),
                icon: BookMarked,
                permissions: [Permissions.documentsRegister, Permissions.documentsManage],
            },
            {
                to: "/counterparties",
                text: msg`Контрагенти`,
                icon: Handshake,
                permissions: [Permissions.documentsCreate, Permissions.counterpartiesManage],
            },
            {
                to: "/case-files",
                text: msg`Справи`,
                icon: FolderArchive,
                permissions: [Permissions.documentsCaseFiles, Permissions.documentsDestroy],
            },
            {
                to: "/appeals",
                text: msg({ message: "Звернення громадян", context: "menu" }),
                icon: Mailbox,
                permissions: [Permissions.appealsView, Permissions.appealsManage],
                duty: Duties.appeals,
            },
            { to: "/signing", text: msg`Підписати файл`, icon: Signature, permissions: [Permissions.signingUse] },
        ],
    },
    {
        id: "communication",
        text: msg`Спілкування`,
        icon: MessageCircle,
        items: [
            { to: "/chats", text: msg`Чати`, icon: MessagesSquare, permissions: [Permissions.chatsUse] },
            { to: "/news", text: msg`Новини`, icon: Newspaper, permissions: [] },
            { to: "/requests", text: msg`Підтримка`, icon: LifeBuoy, permissions: [] },
        ],
    },
    {
        id: "organization",
        text: msg`Організація`,
        icon: Building2,
        items: [
            { to: "/structure", text: msg`Структура`, icon: Network, permissions: [Permissions.structureView] },
            {
                to: "/exchange",
                text: msg`Файли та імпорт`,
                icon: FolderSync,
                // Whoever exports or imports something: the documents, the appeals, the counterparties or the people.
                permissions: [
                    Permissions.documentsView,
                    Permissions.appealsView,
                    Permissions.appealsManage,
                    Permissions.counterpartiesManage,
                    Permissions.usersImport,
                    Permissions.usersExport,
                ],
                membersOnly: true,
            },
            {
                to: "/integrations",
                text: msg`Інтеграції`,
                icon: Webhook,
                permissions: [Permissions.integrationsUse, Permissions.integrationsManage, Permissions.usersManage],
            },
            { to: "/admin", text: msg`Адміністрування`, icon: Shield, permissions: adminPermissions },
        ],
    },
    {
        id: "personal",
        text: msg`Особисте`,
        icon: BookOpen,
        items: [{ to: "/help", text: msg`Довідка`, icon: BookOpen, permissions: [] }],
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
 * @param isGuest Whether they are a guest of the organization.
 * @returns The menu.
 */
export function navigationFor(user: CurrentUser, duties: string[] = [], isGuest = false): Navigation {
    const allowed = (item: NavigationItem) =>
        !(isGuest && item.membersOnly === true) &&
        (item.permissions.length === 0 ||
            item.permissions.some((permission) => hasPermission(user, permission)) ||
            (item.duty !== undefined && hasDuty({ duties }, item.duty)));
    const visible = groups.map((group) => ({ ...group, items: group.items.filter(allowed) })).filter((group) => group.items.length > 0);
    return { home, groups: visible, items: [home, ...visible.flatMap((group) => group.items)] };
}
