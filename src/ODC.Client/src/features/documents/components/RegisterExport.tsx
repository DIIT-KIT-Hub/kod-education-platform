import { useLingui } from "@lingui/react/macro";
import { Download } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { RegisterFormat } from "@/shared/api/schema";
import { Button } from "@/shared/ui/Button";
import { toast } from "@/shared/ui/Toast";
import { exportDocuments } from "@/features/documents/api/documentCardApi";
import type { DocumentFilters } from "@/features/documents/api/documentsApi";
import styles from "./RegisterFilters.module.css";

/** The formats, in the order of the buttons. */
const formats: readonly RegisterFormat[] = ["Xlsx", "Csv"];

/**
 * The export of the register with its filters and sorting: a button for each format, busy until the file is saved.
 * @param props The filters.
 * @returns The buttons.
 */
export function RegisterExport({ filters }: { readonly filters: DocumentFilters }) {
    const { t } = useLingui();
    const [running, setRunning] = useState<RegisterFormat | null>(null);

    /**
     * Exports the documents and reports the start and the end.
     * @param format The format.
     */
    async function run(format: RegisterFormat): Promise<void> {
        setRunning(format);
        toast(t`Експорт документів розпочато. Файл завантажиться, щойно буде готовий.`, { tone: "info" });
        try {
            const fileName = await exportDocuments(filters, format);
            toast(t`Експорт завершено: файл ${fileName} завантажено.`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося експортувати документи. Спробуйте ще раз.`), { tone: "error" });
        }

        setRunning(null);
    }

    return (
        <div className={styles.export}>
            {formats.map((format) => {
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
            })}
        </div>
    );
}
