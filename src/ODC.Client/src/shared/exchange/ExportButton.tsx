import { useLingui } from "@lingui/react/macro";
import { Download, FileSpreadsheet, FileText, FileType } from "lucide-react";
import type { JobDto, ReportFormat } from "@/shared/api/schema";
import { MenuButton, type MenuAction } from "@/shared/ui/MenuButton";
import { useFileOrder } from "./useFileOrder";

/**
 * Props of {@link ExportButton}.
 */
export interface ExportButtonProps {
    /** Orders the file in a format. */
    readonly run: (format: ReportFormat) => Promise<JobDto>;
    /** Whether there is nothing to export. */
    readonly disabled?: boolean;
}

/**
 * The one control of every export in the cabinet: a button with the three formats, each with a line that says what it is
 * for. It only orders the file: the background service makes it, and the person takes it on the page of the files.
 * @param props The props.
 * @returns The control.
 */
export function ExportButton({ run, disabled }: ExportButtonProps) {
    const { t } = useLingui();
    const { busy, order } = useFileOrder();
    const formats: readonly MenuAction<ReportFormat>[] = [
        { value: "Xlsx", label: "Excel", hint: t`Для роботи з даними`, icon: FileSpreadsheet },
        { value: "Pdf", label: "PDF", hint: t`Для друку`, icon: FileText },
        { value: "Csv", label: "CSV", hint: t`Для інших програм`, icon: FileType },
    ];

    return (
        <MenuButton
            label={t`Експорт`}
            menuLabel={t`Формат файлу`}
            icon={Download}
            actions={formats}
            busy={busy}
            disabled={disabled}
            onChoose={(format) => void order(() => run(format))}
        />
    );
}
