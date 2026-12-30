import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { FileSpreadsheet, ListChecks, SearchX, Upload } from "lucide-react";
import { useState, type ReactNode } from "react";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { FileDrop } from "@/shared/ui/FileDrop";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { StepProgress } from "@/shared/ui/StepProgress";
import { toast } from "@/shared/ui/Toast";
import { importProgress } from "./jobs";
import { jobsApi, rememberJob, type ImportKind } from "./jobsApi";
import { JobView } from "./JobView";
import { useJob } from "./useJob";

/** The largest import file (matches FileRules.MaxImportSize). */
const maxImportBytes = 5 * 1024 * 1024;

/** The view parameter that keeps the job, so a reload or the way back shows it again. */
const jobParam = "job";

/**
 * Props of {@link ImportWizard}.
 */
export interface ImportWizardProps {
    /** What is imported. */
    readonly kind: ImportKind;
    /** The accepted extensions. */
    readonly accept: string;
    /** What the rows of the file mean, under the title of the first step. */
    readonly about: string;
    /** The line of the empty drop zone. */
    readonly dropTitle: string;
    /** What the file may have and what the import does with it. */
    readonly hint: string;
    /** The template with the words of its columns, beside the first step. */
    readonly template: ReactNode;
}

/**
 * An import from the file to its result: the file is given, the cabinet checks it in the background, the person looks at the
 * report and confirms, and only then something changes. Every step is a state of the job on the server, so a closed page
 * loses nothing: the job is found in «Файли та імпорт».
 * @param props The props.
 * @returns The steps with the current one.
 */
export function ImportWizard({ kind, accept, about, dropTitle, hint, template }: ImportWizardProps) {
    const { t, i18n } = useLingui();
    const [params, setParams] = useViewParams();
    const id = params.get(jobParam);
    const job = useJob(id);
    const start = importProgress(null);

    /**
     * Shows a job, or the first step again; the pages of the former report go with it.
     * @param next The job.
     */
    function show(next: string | null): void {
        setParams(next === null ? new URLSearchParams() : new URLSearchParams({ [jobParam]: next }));
    }

    if (id !== null && job.data) {
        return <JobView key={id} job={job.data} onAnotherFile={() => show(null)} />;
    }

    if (id !== null) {
        return isRefusal(job.error) ? (
            <Card>
                <EmptyState icon={SearchX} title={t`Імпорт не знайдено`} text={t`Можливо, його звіт уже видалено. Почніть з файлу знову.`}>
                    <Button icon={Upload} onClick={() => show(null)}>
                        {t`Обрати файл`}
                    </Button>
                </EmptyState>
            </Card>
        ) : (
            <SkeletonText />
        );
    }

    return (
        <div className={layout.stackLg}>
            <StepProgress label={t`Хід імпорту`} steps={start.steps.map((step) => i18n._(step))} current={start.current} />
            <div className={layout.split}>
                <FileStep kind={kind} accept={accept} about={about} dropTitle={dropTitle} hint={hint} onStarted={show} />
                {template}
            </div>
        </div>
    );
}

/**
 * Props of {@link FileStep}.
 */
interface FileStepProps extends Omit<ImportWizardProps, "template"> {
    /** Called with the job that checks the file. */
    readonly onStarted: (id: string) => void;
}

/**
 * The first step: a file is chosen and given to the cabinet, which begins with a check that changes nothing.
 * @param props The props.
 * @returns The card.
 */
function FileStep({ kind, accept, about, dropTitle, hint, onStarted }: FileStepProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [file, setFile] = useState<File | null>(null);
    const [busy, setBusy] = useState(false);

    /**
     * Keeps the chosen file unless it is too large.
     * @param files The chosen files.
     */
    function choose(files: readonly File[]): void {
        const chosen = files[0] ?? null;
        if (chosen && chosen.size > maxImportBytes) {
            setFile(null);
            toast(t`Файл імпорту не може бути більшим за 5 МБ.`, { tone: "warning" });
            return;
        }

        setFile(chosen);
    }

    /**
     * Gives the file to the cabinet.
     * @param chosen The file.
     */
    async function check(chosen: File): Promise<void> {
        setBusy(true);
        try {
            const job = await jobsApi.startImport(kind, chosen);
            rememberJob(queryClient, job);
            onStarted(job.id);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося передати файл. Спробуйте ще раз.`), { tone: "error" });
        }

        setBusy(false);
    }

    return (
        <Card title={t`Оберіть файл`} subtitle={about}>
            <FileDrop icon={FileSpreadsheet} accept={accept} disabled={busy} title={file?.name ?? dropTitle} hint={hint} onFiles={choose} />
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {t`Спершу кабінет лише перевірить файл. Дані зміняться після того, як Ви переглянете звіт і підтвердите імпорт.`}
            </p>
            <div className={layout.cluster}>
                <Button icon={ListChecks} disabled={!file} busy={busy} onClick={() => file && void check(file)}>
                    {t({ message: "Перевірити", context: "import" })}
                </Button>
            </div>
        </Card>
    );
}
