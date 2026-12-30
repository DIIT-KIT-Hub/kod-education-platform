import { plural } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ArrowRight, CircleCheck, Download, MailCheck, Upload, X } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ImportOutcome, JobDto } from "@/shared/api/schema";
import { formatDateTime, formatNumber } from "@/shared/i18n/format";
import { downloadFile } from "@/shared/lib/download";
import { hasPermission, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Progress } from "@/shared/ui/Progress";
import { StepProgress } from "@/shared/ui/StepProgress";
import { toast } from "@/shared/ui/Toast";
import { ImportReport } from "./ImportReport";
import { isApplying, isUnderWay, progressOf, subjectOf } from "./jobs";
import { jobFileUrl, jobKeys, jobProblemsUrl, jobsApi, rememberJob } from "./jobsApi";

/** What a job is doing for the person now. */
type Action = "download" | "problems" | "confirm" | "cancel";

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
 * The actions of a job with the one that runs: the others wait for it.
 * @param job The job.
 * @returns The running action and the actions.
 */
function useJobActions(job: JobDto) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [running, setRunning] = useState<Action | null>(null);

    /**
     * Runs an action; a refusal is a toast, and the job is read again: it may have moved on meanwhile.
     * @param action The action.
     * @param work What it does.
     * @param failed The text of a failure the server did not explain.
     */
    async function run(action: Action, work: () => Promise<void>, failed: string): Promise<void> {
        setRunning(action);
        try {
            await work();
        } catch (failure) {
            toast(describeError(failure, failed), { tone: "error" });
            void queryClient.invalidateQueries({ queryKey: jobKeys.all });
        }

        setRunning(null);
    }

    /**
     * Saves a file of the job.
     * @param action Which file.
     * @param url Its address.
     * @param fallbackName The name to save under when the server gives none.
     * @returns Settles when it is over.
     */
    function save(action: Action, url: string, fallbackName: string): Promise<void> {
        return run(
            action,
            async () => {
                const name = await downloadFile(url, fallbackName);
                toast(t`Файл ${name} завантажено.`);
            },
            t`Не вдалося завантажити файл. Спробуйте ще раз.`,
        );
    }

    return {
        running,
        download: () => save("download", jobFileUrl(job.id), job.fileName ?? "export"),
        downloadProblems: () => save("problems", jobProblemsUrl(job.id), "import-errors.xlsx"),
        confirm: () =>
            run(
                "confirm",
                async () => {
                    rememberJob(queryClient, await jobsApi.confirm(job.id));
                    toast(t`Імпорт розпочато. Це може тривати кілька хвилин.`, { tone: "info" });
                },
                t`Не вдалося розпочати імпорт. Спробуйте ще раз.`,
            ),
        cancel: () =>
            run(
                "cancel",
                async () => {
                    await jobsApi.cancel(job.id);
                    await queryClient.invalidateQueries({ queryKey: jobKeys.all });
                    toast(job.direction === "Export" ? t`Експорт скасовано.` : t`Імпорт скасовано. Дані не змінено.`);
                },
                t`Не вдалося скасувати. Спробуйте ще раз.`,
            ),
    };
}

/**
 * Props of {@link CancelButton}.
 */
interface CancelButtonProps {
    /** The job. */
    readonly job: JobDto;
    /** The action that runs. */
    readonly running: Action | null;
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
                <p>{t`Сторінку можна закрити: готовий файл чекатиме тут, а кабінет надішле Вам сповіщення.`}</p>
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
                    {job.error}
                </Alert>
                <p>{t`Щоб спробувати ще раз, відкрийте потрібний перелік і натисніть «Експорт».`}</p>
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
                    ? t`Експорт скасовано. Щоб почати знову, відкрийте потрібний перелік і натисніть «Експорт».`
                    : t`Файл більше не доступний. Щоб отримати свіжий, відкрийте потрібний перелік і натисніть «Експорт».`}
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
                        ? t`Сторінку можна закрити: результат чекатиме у «Файли та імпорт», а кабінет надішле Вам сповіщення.`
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

    return (
        <Card title={t`Імпорт не виконано`}>
            {job.state === "Failed" ? (
                <Alert tone="danger" title={t`Нічого не імпортовано`}>
                    {job.error}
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
    return (
        <Card title={t`Імпорт виконано`}>
            <Alert tone="outline" icon={CircleCheck}>
                {t`Створено: ${created}, оновлено: ${updated}.`}
            </Alert>
            <ImportReport report={report} />
            {job.kind === "people.users" && report.created > 0 && (
                <Alert tone="outline" icon={MailCheck}>
                    {t`Нові користувачі активують облікові записи самі, паролі ніхто не передає. Кабінет надсилає їм запрошення листом. Якщо надсилання листів не налаштовано, повідомте їх про активацію самі: вона починається на сторінці входу.`}
                </Alert>
            )}
            <div className={layout.cluster}>
                <SubjectLink job={job} primary />
                <AnotherFile job={job} onAnotherFile={onAnotherFile} />
            </div>
        </Card>
    );
}
