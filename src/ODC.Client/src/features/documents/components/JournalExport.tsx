import { useLingui } from "@lingui/react/macro";
import { Download } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { RegisterFormat } from "@/shared/api/schema";
import { Button } from "@/shared/ui/Button";
import { toast } from "@/shared/ui/Toast";
import { exportJournal, type JournalFilters } from "@/features/documents/api/registrationApi";

/** The formats, in the order of the buttons. */
const formats: readonly RegisterFormat[] = ["Xlsx", "Csv"];

/**
 * Props of {@link JournalExport}.
 */
export interface JournalExportProps {
    /** The journal. */
    readonly journalId: string;
    /** The filters of its book. */
    readonly filters: JournalFilters;
}

/**
 * The export of a book with its filters: a button for each format, busy until the file is saved.
 * @param props The props.
 * @returns The buttons.
 */
export function JournalExport({ journalId, filters }: JournalExportProps) {
    const { t } = useLingui();
    const [running, setRunning] = useState<RegisterFormat | null>(null);

    /**
     * Exports the book.
     * @param format The format.
     */
    async function run(format: RegisterFormat): Promise<void> {
        setRunning(format);
        try {
            const fileName = await exportJournal(journalId, filters, format);
            toast(t`Експорт завершено: файл ${fileName} завантажено.`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося експортувати журнал. Спробуйте ще раз.`), { tone: "error" });
        }

        setRunning(null);
    }

    return formats.map((format) => {
        const name = format.toUpperCase();
        return (
            <Button
                key={format}
                variant="secondary"
                size="sm"
                icon={Download}
                busy={running === format}
                disabled={running !== null}
                onClick={() => void run(format)}
            >
                {t`Експорт ${name}`}
            </Button>
        );
    });
}
