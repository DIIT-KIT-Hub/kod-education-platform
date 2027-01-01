import { plural } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { ArrowRight, CircleCheck, Download, MailCheck, Upload, X } from "lucide-react";
import type { ImportOutcome, JobDto } from "@/shared/api/schema";
import { formatDateTime, formatNumber } from "@/shared/i18n/format";
import { hasPermission, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Progress } from "@/shared/ui/Progress";
import { StepProgress } from "@/shared/ui/StepProgress";
import { ImportReport } from "./ImportReport";
import { isApplying, isUnderWay, progressOf, subjectOf } from "./jobs";
import { useJobActions, type JobAction } from "./useJobActions";
import { useSeenJobs } from "./useSeenJobs";

/**
 * Props of {@link JobView}.
 */
export interface JobViewProps {
    /** The job. */
    readonly job: JobDto;
    /** Begins an import with another file (the import page itself); elsewhere the job leads to that page. */
    readonly onAnotherFile?: () => void;
}

/**
 * A job from its beginning to its end: the steps, what the cabinet does now, the report of an import and what the person
 * can do next. Shown on the page of the job and inside the import pages.
 * @param props The props.
 * @returns The steps and the card.
 */
export function JobView({ job, onAnotherFile }: JobViewProps) {
    const { t, i18n } = useLingui();
    const progress = progressOf(job);
    useSeenJobs([job]);
    return (
        <div className={layout.stackLg}>
            {progress && (
                <StepProgress
                    label={job.direction === "Export" ? t`Хід експорту` : t`Хід імпорту`}
                    steps={progress.steps.map((step) => i18n._(step))}
                    current={progress.current}
                />
            )}
            {job.direction === "Export" ? <ExportStage job={job} /> : <ImportStage job={job} onAnotherFile={onAnotherFile} />}
        </div>
    );
}

/**
 * Props of {@link CancelButton}.
 */
interface CancelButtonProps {
    /** The job. */
    readonly job: JobDto;
    /** The action that runs. */
    readonly running: JobAction | null;
    /** Gives the job up. */
    readonly onCancel: () => void;
}

/**
 * Gives a job up while it may be: nothing was changed by it yet, so nobody is asked twice.
 * @param props The props.
 * @returns The button, or nothing once it is too late.
 */
function CancelButton({ job, running, onCancel }: CancelButtonProps) {
    const { t } = useLingui();
    return (
        job.canCancel && (
            <Button
                variant="secondary"
                icon={X}
                busy={running === "cancel"}
                disabled={running !== null && running !== "cancel"}
                onClick={onCancel}
            >
                {t`Скасувати`}
            </Button>
        )
    );
}

/**
 * Props of {@link SubjectLink}.
 */
interface SubjectLinkProps {
    /** The job. */
    readonly job: JobDto;
    /** Whether it is the main way on. */
    readonly primary?: boolean;
}

/**
 * The way to the data of a job, for whoever may open their page.
 * @param props The props.
 * @returns The link, or nothing.
 */
function SubjectLink({ job, primary = false }: SubjectLinkProps) {
    const { i18n } = useLingui();
    const user = useCurrentUser();
    const page = subjectOf(job.kind).page;
    if (!page || (page.permission && !hasPermission(user, page.permission))) {
        return null;
    }

    return (
        <ButtonLink to={page.to} variant={primary ? "primary" : "secondary"} iconEnd={ArrowRight}>
            {i18n._(page.label)}
        </ButtonLink>
    );
}

/**
 * Props of {@link ExportStage}.
 */
interface ExportStageProps {
    /** The export. */
    readonly job: JobDto;
}

/**
 * An export: the file being made, the file to take, or why there is none and where to ask again.
 * @param props The props.
 * @returns The card.
 */
function ExportStage({ job }: ExportStageProps) {
    const { t } = useLingui();
    const actions = useJobActions(job);
    const until = formatDateTime(job.expiresAt);
    if (isUnderWay(job)) {
        return (
            <Card title={t`Файл готується`}>
                <p>{t`Сторінку можна закрити: готовий файл чекатиме тут. Про довгу підготовку кабінет надішле сповіщення.`}</p>
                <Progress />
                <div className={layout.cluster}>
                    <CancelButton job={job} running={actions.running} onCancel={() => void actions.cancel()} />
                </div>
            </Card>
        );
    }

    if (job.canDownload) {
        return (
            <Card title={t`Файл готовий`}>
                <p>
                    {job.expiresAt
                        ? t`Файл доступний до ${until}. Дані в ньому — на мить, коли його зробили.`
                        : t`Дані у файлі — на мить, коли його зробили.`}
                </p>
                <div className={layout.cluster}>
                    <Button icon={Download} busy={actions.running === "download"} onClick={() => void actions.download()}>
                        {t`Завантажити`}
                    </Button>
                </div>
            </Card>
        );
    }

    if (job.state === "Failed") {
        return (
            <Card title={t`Файла немає`}>
                <Alert tone="danger" title={t`Не вдалося зробити файл`}>
                    {job.error || t`Подробиці видалено разом із персональними даними.`}
                </Alert>
                <p>{t`Щоб спробувати ще раз, замовте файл знову на тій самій сторінці.`}</p>
                <div className={layout.cluster}>
                    <SubjectLink job={job} primary />
                </div>
            </Card>
        );
    }

    return (
        <Card title={t`Файла немає`}>
            <p>
                {job.state === "Cancelled"
                    ? t`Експорт скасовано. Щоб почати знову, замовте файл на тій самій сторінці.`
                    : t`Файл більше не доступний. Щоб отримати свіжий, замовте його знову на тій самій сторінці.`}
            </p>
            <div className={layout.cluster}>
                <SubjectLink job={job} primary />
            </div>
        </Card>
    );
}

/**
 * Props of {@link ImportStage}.
 */
interface ImportStageProps {
    /** The import. */
    readonly job: JobDto;
    /** Begins an import with another file. */
    readonly onAnotherFile?: (() => void) | undefined;
}

/**
 * An import: the check of the file, its report with what to correct or to confirm, and the result.
 * @param props The props.
 * @returns The card.
 */
function ImportStage({ job, onAnotherFile }: ImportStageProps) {
    const { t } = useLingui();
    const actions = useJobActions(job);
    const { report } = job;
    if (isUnderWay(job)) {
        const applying = isApplying(job);
        return (
            <Card title={applying ? t`Кабінет зберігає записи` : t`Кабінет перевіряє файл`}>
                <p>
                    {applying
                        ? t`Сторінку можна закрити: результат чекатиме у «Файли та імпорт». Про довге збереження кабінет надішле сповіщення.`
                        : t`Дані ще не змінюються. Сторінку можна закрити: звіт чекатиме у «Файли та імпорт».`}
                </p>
                <Progress />
                <div className={layout.cluster}>
                    <CancelButton job={job} running={actions.running} onCancel={() => void actions.cancel()} />
                </div>
            </Card>
        );
    }

    if (report?.applied) {
        return <ImportDone job={job} report={report} onAnotherFile={onAnotherFile} />;
    }

    const problems = report?.problems.length ?? 0;
    if (report && problems > 0) {
        return (
            <Card title={t`Файл треба виправити`}>
                <Alert tone="danger" title={t`Знайдено помилок: ${problems}`}>
                    {t`Нічого не імпортовано. Виправте ці рядки у своєму файлі й перевірте його ще раз.`}
                </Alert>
                <ImportReport report={report} />
                <div className={layout.cluster}>
                    <AnotherFile job={job} primary onAnotherFile={onAnotherFile} />
                    <Button
                        variant="secondary"
                        icon={Download}
                        busy={actions.running === "problems"}
                        disabled={actions.running === "cancel"}
                        onClick={() => void actions.downloadProblems()}
                    >
                        {t`Завантажити помилки (Excel)`}
                    </Button>
                    <CancelButton job={job} running={actions.running} onCancel={() => void actions.cancel()} />
                </div>
            </Card>
        );
    }

    if (job.state === "AwaitingConfirmation" && report) {
        const count = report.created + report.updated;
        return (
            <Card title={t`Файл перевірено`}>
                <Alert tone="outline" icon={CircleCheck}>
                    {count > 0
                        ? t`Помилок не знайдено. Дані зміняться лише після Вашого підтвердження.`
                        : t`Помилок не знайдено, але змінювати нічого: у кабінеті вже такі самі дані.`}
                </Alert>
                <ImportReport report={report} />
                <div className={layout.cluster}>
                    {job.canConfirm && count > 0 && (
                        <Button
                            icon={Upload}
                            busy={actions.running === "confirm"}
                            disabled={actions.running === "cancel"}
                            onClick={() => void actions.confirm()}
                        >
                            {t`Імпортувати ${plural(count, { one: "# запис", few: "# записи", many: "# записів", other: "# запису" })}`}
                        </Button>
                    )}
                    {count === 0 && <AnotherFile job={job} primary onAnotherFile={onAnotherFile} />}
                    <CancelButton job={job} running={actions.running} onCancel={() => void actions.cancel()} />
                </div>
            </Card>
        );
    }

    if (job.state === "Succeeded") {
        // The report goes after three days, what it told of stays.
        return (
            <Card title={t`Імпорт виконано`}>
                <p>{t`Дані збережено. Звіт уже видалено.`}</p>
                <div className={layout.cluster}>
                    <SubjectLink job={job} primary />
                    <AnotherFile job={job} onAnotherFile={onAnotherFile} />
                </div>
            </Card>
        );
    }

    return (
        <Card title={t`Імпорт не виконано`}>
            {job.state === "Failed" ? (
                <Alert tone="danger" title={t`Нічого не імпортовано`}>
                    {job.error || t`Подробиці видалено разом із персональними даними.`}
                </Alert>
            ) : (
                <p>
                    {job.state === "Cancelled"
                        ? t`Імпорт скасовано, дані кабінету не змінено.`
                        : t`Файл не підтвердили вчасно, тож кабінет його видалив. Дані не змінено.`}
                </p>
            )}
            {report && <ImportReport report={report} />}
            <div className={layout.cluster}>
                <AnotherFile job={job} primary onAnotherFile={onAnotherFile} />
            </div>
        </Card>
    );
}

/**
 * Props of {@link AnotherFile}.
 */
interface AnotherFileProps {
    /** The import. */
    readonly job: JobDto;
    /** Whether it is the main way on. */
    readonly primary?: boolean;
    /** Begins an import with another file on this very page. */
    readonly onAnotherFile?: (() => void) | undefined;
}

/**
 * The way to the next file: here on the import page, else a link to it.
 * @param props The props.
 * @returns The button or the link; nothing for data without an import page.
 */
function AnotherFile({ job, primary = false, onAnotherFile }: AnotherFileProps) {
    const { t } = useLingui();
    const variant = primary ? "primary" : "secondary";
    const page = subjectOf(job.kind).importPage;
    if (onAnotherFile) {
        return (
            <Button variant={variant} icon={Upload} onClick={onAnotherFile}>
                {t`Обрати інший файл`}
            </Button>
        );
    }

    return page ? (
        <ButtonLink to={page} variant={variant} icon={Upload}>
            {t`Обрати інший файл`}
        </ButtonLink>
    ) : null;
}

/**
 * Props of {@link ImportDone}.
 */
interface ImportDoneProps {
    /** The import. */
    readonly job: JobDto;
    /** What it did. */
    readonly report: ImportOutcome;
    /** Begins an import with another file. */
    readonly onAnotherFile?: (() => void) | undefined;
}

/**
 * A finished import: what it changed, what follows for the new records and the way to them.
 * @param props The props.
 * @returns The card.
 */
function ImportDone({ job, report, onAnotherFile }: ImportDoneProps) {
    const { t } = useLingui();
    const created = formatNumber(report.created);
    const updated = formatNumber(report.updated);
    const notes = report.notes ?? [];
    return (
        <Card title={t`Імпорт виконано`}>
            <Alert tone="outline" icon={CircleCheck}>
                {t`Створено: ${created}, оновлено: ${updated}.`}
            </Alert>
            <ImportReport report={report} />
            {job.kind === "people.users" && (report.created > 0 || notes.length > 0) && (
                <Alert tone="outline" icon={MailCheck}>
                    {notes.map((note) => (
                        <p key={note}>{note}</p>
                    ))}
                    {report.created > 0 && (
                        <p>{t`Нові користувачі активують облікові записи самі, паролі ніхто не передає. Активація починається на сторінці входу.`}</p>
                    )}
                </Alert>
            )}
            <div className={layout.cluster}>
                <SubjectLink job={job} primary />
                <AnotherFile job={job} onAnotherFile={onAnotherFile} />
            </div>
        </Card>
    );
}
