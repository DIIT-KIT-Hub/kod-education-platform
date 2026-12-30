import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { Download, FileSpreadsheet, FileText, FileType } from "lucide-react";
import { useState } from "react";
import { useNavigate } from "react-router";
import { describeError } from "@/shared/api/problem";
import type { ReportFormat } from "@/shared/api/schema";
import { MenuButton, type MenuAction } from "@/shared/ui/MenuButton";
import { toast } from "@/shared/ui/Toast";
import { rememberJob, type ExportOutcome } from "./jobsApi";

/**
 * Props of {@link ExportButton}.
 */
export interface ExportButtonProps {
    /** Asks the server for the file in a format (`receiveExport` takes its answer). */
    readonly run: (format: ReportFormat) => Promise<ExportOutcome>;
    /** Whether there is nothing to export. */
    readonly disabled?: boolean;
}

/**
 * The one control of every export in the cabinet: a button with the three formats, each with a line that says what it is
 * for. The file is saved once the server has made it; one too large for that is made in the background, and the
 * notification leads to its page.
 * @param props The props.
 * @returns The control.
 */
export function ExportButton({ run, disabled }: ExportButtonProps) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    const formats: readonly MenuAction<ReportFormat>[] = [
        { value: "Xlsx", label: "Excel", hint: t`Для роботи з даними`, icon: FileSpreadsheet },
        { value: "Pdf", label: "PDF", hint: t`Для друку`, icon: FileText },
        { value: "Csv", label: "CSV", hint: t`Для інших програм`, icon: FileType },
    ];

    /**
     * Tells how the export ended.
     * @param outcome The saved file or the job.
     */
    function tell(outcome: ExportOutcome): void {
        if (outcome.job === undefined) {
            const { fileName } = outcome;
            toast(t`Експорт завершено: файл ${fileName} завантажено.`);
            return;
        }

        const { job } = outcome;

        rememberJob(queryClient, job);
        toast(t`Файл великий, тож кабінет готує його у фоні. Він з'явиться у «Файли та імпорт».`, {
            tone: "info",
            action: { label: t`Показати`, run: () => void navigate(`/exchange/${job.id}`) },
        });
    }

    /**
     * Exports in a format.
     * @param format The format.
     */
    async function start(format: ReportFormat): Promise<void> {
        setBusy(true);
        toast(t`Експорт розпочато. Файл завантажиться, щойно буде готовий.`, { tone: "info" });
        try {
            tell(await run(format));
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося експортувати дані. Спробуйте ще раз.`), { tone: "error" });
        }

        setBusy(false);
    }

    return (
        <MenuButton
            label={t`Експорт`}
            menuLabel={t`Формат файлу`}
            icon={Download}
            actions={formats}
            busy={busy}
            disabled={disabled}
            onChoose={(format) => void start(format)}
        />
    );
}
