import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import {
    BookMarked,
    Building2,
    CalendarOff,
    Construction,
    DatabaseBackup,
    Files,
    FileSpreadsheet,
    History,
    Layers,
    LifeBuoy,
    LogIn,
    Network,
    Newspaper,
    Shield,
    Tags,
    Users,
    type LucideIcon,
} from "lucide-react";
import { hasPermission, Permissions, type CurrentUser } from "./session";

/**
 * A section of the administration.
 */
export interface AdminSection {
    /** Its address. */
    readonly to: string;
    /** Its name. */
    readonly title: MessageDescriptor;
    /** What one does there. */
    readonly description: MessageDescriptor;
    /** What it offers a reader who may change nothing there, with the permission to change. */
    readonly readOnly?: { readonly permission: string; readonly description: MessageDescriptor };
    /** Its icon. */
    readonly icon: LucideIcon;
    /** Any of them reveals the section. */
    readonly permissions: readonly string[];
    /** The permission of another section that already leads here: its holder needs no card of its own. */
    readonly within?: string;
}

/** The sections in their order. */
const sections: readonly AdminSection[] = [
    {
        to: "/admin/users",
        title: msg`Користувачі`,
        description: msg`Облікові записи, посади, блокування, скидання пароля та 2FA.`,
        readOnly: { permission: Permissions.usersManage, description: msg`Працівники, їхні посади та статуси облікових записів.` },
        icon: Users,
        permissions: [Permissions.usersView],
    },
    {
        to: "/admin/users/import",
        title: msg`Імпорт і експорт`,
        description: msg`Масове додавання та експорт користувачів у форматах XLSX і CSV.`,
        icon: FileSpreadsheet,
        permissions: [Permissions.usersImport, Permissions.usersExport],
        within: Permissions.usersView,
    },
    {
        to: "/admin/roles",
        title: msg`Ролі та дозволи`,
        description: msg`Набори дозволів, які людина отримує разом із посадою.`,
        icon: Shield,
        permissions: [Permissions.rolesManage],
    },
    {
        to: "/admin/organizations",
        title: msg`Організації`,
        description: msg`Бази організацій: статус, призупинення, видалення, паролі.`,
        icon: Building2,
        permissions: [Permissions.administrationAll],
    },
    {
        to: "/admin/sign-in-providers",
        title: msg`Провайдери входу`,
        description: msg`Вхід обліковим записом організації замість пароля: Entra ID, Google Workspace, Keycloak.`,
        icon: LogIn,
        permissions: [Permissions.administrationAll],
    },
    {
        to: "/admin/backups",
        title: msg`Резервні копії`,
        description: msg`Чи є свіжі копії платформи й організацій, коли їх створено.`,
        icon: DatabaseBackup,
        permissions: [Permissions.administrationAll],
    },
    {
        to: "/admin/maintenance",
        title: msg`Обслуговування`,
        description: msg`Планові роботи, на час яких кабінет закривають для всіх.`,
        icon: Construction,
        permissions: [Permissions.administrationAll],
    },
    {
        to: "/admin/units",
        title: msg`Організації та підрозділи`,
        description: msg`Організації та їхні підрозділи: департаменти, відділи, філії.`,
        icon: Network,
        permissions: [Permissions.structureManage],
    },
    {
        to: "/admin/unit-types",
        title: msg`Типи підрозділів`,
        description: msg`Назви рівнів структури: організація, департамент, відділ, сектор…`,
        icon: Layers,
        permissions: [Permissions.structureManage],
    },
    {
        to: "/admin/document-types",
        title: msg`Види документів`,
        description: msg`Власні поля, нумерація та маршрути за замовчуванням для кожного виду документа.`,
        icon: Files,
        permissions: [Permissions.documentsTypes],
    },
    {
        to: "/admin/registration-journals",
        title: msg`Журнали реєстрації`,
        description: msg`Журнали вхідних, вихідних і внутрішніх документів: індекси, підрозділи, порядок.`,
        icon: BookMarked,
        permissions: [Permissions.documentsJournals],
    },
    {
        to: "/admin/appeal-topics",
        title: msg`Теми звернень`,
        description: msg`Теми, за якими групують звернення громадян у реєстрі та звіті.`,
        icon: Tags,
        permissions: [Permissions.appealsManage],
    },
    {
        to: "/admin/non-working-days",
        title: msg`Неробочі дні`,
        description: msg`Свята й перенесені вихідні, які не входять до строків у робочих днях.`,
        icon: CalendarOff,
        permissions: [Permissions.appealsManage],
    },
    {
        to: "/news/manage",
        title: msg`Новини`,
        description: msg`Оголошення кабінету, які бачать усі користувачі в кожній організації.`,
        icon: Newspaper,
        permissions: [Permissions.newsManage],
    },
    {
        to: "/admin/requests",
        title: msg`Звернення до підтримки`,
        description: msg`Помилки, пропозиції та запитання користувачів: відповіді, виконавці, статус.`,
        icon: LifeBuoy,
        permissions: [Permissions.ticketsManage],
    },
    {
        to: "/admin/audit",
        title: msg`Журнал аудиту`,
        description: msg`Хто, коли й що змінив: права, облікові записи, документи.`,
        icon: History,
        permissions: [Permissions.auditView],
    },
];

/**
 * The sections of the administration a person may open, in the order of the hub.
 * @param user The person.
 * @returns The sections; exactly one means that the hub offers no choice and leads straight to it.
 */
export function adminSectionsOf(user: CurrentUser): readonly AdminSection[] {
    return sections.filter(
        (section) =>
            section.permissions.some((permission) => hasPermission(user, permission)) &&
            (section.within === undefined || !hasPermission(user, section.within)),
    );
}
