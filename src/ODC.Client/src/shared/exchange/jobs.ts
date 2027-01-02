import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import {
    Archive,
    BookMarked,
    BookUser,
    BriefcaseBusiness,
    ClipboardList,
    FileCheck,
    FileText,
    Handshake,
    Mailbox,
    Package,
    ScrollText,
    ShieldCheck,
    Stamp,
    Users,
    type LucideIcon,
} from "lucide-react";
import type { JobDto, JobState } from "@/shared/api/schema";
import { Permissions } from "@/shared/session/session";

/**
 * The page of the data an export or an import works with: an export is asked for again there, an import shows its result.
 */
export interface JobPage {
    /** The route. */
    readonly to: string;
    /** The label of the way there. */
    readonly label: MessageDescriptor;
    /** The permission the page asks for beside that of the export or the import. */
    readonly permission?: string;
}

/**
 * What an export or an import works with.
 */
export interface JobSubject {
    /** The name of the data. */
    readonly name: MessageDescriptor;
    /** The icon. */
    readonly icon: LucideIcon;
    /** The page of these data. */
    readonly page?: JobPage;
    /** The page that imports them. */
    readonly importPage?: string;
    /** The beginnings of the query keys an import makes stale. */
    readonly stale?: readonly string[];
}

/** The subjects by the kinds of the server. */
const subjects: Readonly<Record<string, JobSubject>> = {
    "documents.register": {
        name: msg`Документи`,
        icon: FileText,
        page: { to: "/documents", label: msg`До документів` },
    },
    "documents.journal": {
        name: msg`Журнал реєстрації`,
        icon: BookMarked,
        page: { to: "/documents/journals", label: msg`До журналів` },
    },
    "documents.resolutions": {
        name: msg`Доручення`,
        icon: ClipboardList,
        page: { to: "/documents/resolutions", label: msg`До доручень` },
    },
    "documents.seals": {
        name: msg`Журнал печатки`,
        icon: Stamp,
        page: { to: "/documents/seal-uses", label: msg`До журналу печатки` },
    },
    "documents.contracts": {
        name: msg`Договори`,
        icon: ScrollText,
        page: { to: "/contracts", label: msg`До договорів` },
    },
    "documents.counterparties": {
        name: msg`Контрагенти`,
        icon: Handshake,
        page: { to: "/counterparties", label: msg`До контрагентів` },
        importPage: "/counterparties/import",
        stale: ["counterparties", "documents"],
    },
    "documents.acquaintance": { name: msg`Лист ознайомлення`, icon: BookUser },
    "documents.acquaintance-sheet": { name: msg`Лист ознайомлення`, icon: BookUser },
    "documents.signature-sheet": { name: msg`Аркуш підписів`, icon: FileCheck },
    "documents.verification-protocol": { name: msg`Протокол перевірки`, icon: ShieldCheck },
    "documents.case-archive": {
        name: msg`Архівний пакет справи`,
        icon: Archive,
        page: { to: "/case-files", label: msg`До справ` },
    },
    "documents.appeals": {
        name: msg`Звіт про звернення громадян`,
        icon: Mailbox,
        page: { to: "/appeals/report", label: msg`До звіту` },
    },
    "documents.deal-timeline": {
        name: msg`Хронологія угоди`,
        icon: BriefcaseBusiness,
        page: { to: "/deals", label: msg`До угод` },
    },
    "people.users": {
        name: msg`Користувачі`,
        icon: Users,
        page: { to: "/admin/users", label: msg`До користувачів`, permission: Permissions.usersView },
        importPage: "/admin/users/import",
        stale: ["admin"],
    },
};

/** What a kind this version of the page does not know is called. */
const unknownSubject: JobSubject = { name: msg`Дані кабінету`, icon: Package };

/**
 * What a job works with.
 * @param kind The kind of the server (`people.users`).
 * @returns The subject.
 */
export function subjectOf(kind: string): JobSubject {
    return (Object.hasOwn(subjects, kind) ? subjects[kind] : undefined) ?? unknownSubject;
}

/**
 * Tells whether the cabinet still works on a job by itself.
 * @param job The job.
 * @param job.state Where it is.
 * @returns True while it waits for its turn or runs.
 */
export function isUnderWay({ state }: { readonly state: JobState }): boolean {
    return state === "Queued" || state === "Running";
}

/**
 * Tells whether an import under way already saves the rows: its report of the check is there, so the person has confirmed
 * it. Before that the cabinet only checks the file.
 * @param job The job.
 * @returns True after the confirmation.
 */
export function isApplying(job: Pick<JobDto, "state" | "report">): boolean {
    return isUnderWay(job) && job.report !== null;
}

/** The steps of an export. */
const exportSteps: readonly MessageDescriptor[] = [msg`Запит прийнято`, msg`Підготовка файлу`, msg`Файл готовий`];

/** The steps of an import. */
const importSteps: readonly MessageDescriptor[] = [
    msg`Файл`,
    msg({ message: "Перевірка", context: "import" }),
    msg({ message: "Підтвердження", context: "import" }),
    msg({ message: "Імпорт", context: "import" }),
];

/**
 * How far a job came.
 */
export interface JobSteps {
    /** The titles of its steps. */
    readonly steps: readonly MessageDescriptor[];
    /** The index of the current one; past the last one when everything is done. */
    readonly current: number;
}

/**
 * The steps of an import with the place of its job: only what the server said, never a share of the work.
 * @param job The job; null before a file is given.
 * @returns The steps.
 */
export function importProgress(job: Pick<JobDto, "state" | "report"> | null): JobSteps {
    if (!job) {
        return { steps: importSteps, current: 0 };
    }

    if (job.state === "Succeeded") {
        return { steps: importSteps, current: importSteps.length };
    }

    if (isApplying(job)) {
        return { steps: importSteps, current: 3 };
    }

    return { steps: importSteps, current: job.state === "AwaitingConfirmation" && !job.report?.problems.length ? 2 : 1 };
}

/**
 * The steps of a job; a job that ended without its result has none to show.
 * @param job The job.
 * @returns The steps, or null.
 */
export function progressOf(job: Pick<JobDto, "direction" | "state" | "report">): JobSteps | null {
    if (job.state === "Failed" || job.state === "Cancelled" || job.state === "Expired") {
        return null;
    }

    if (job.direction === "Import") {
        return importProgress(job);
    }

    return { steps: exportSteps, current: job.state === "Succeeded" ? exportSteps.length : 1 };
}
