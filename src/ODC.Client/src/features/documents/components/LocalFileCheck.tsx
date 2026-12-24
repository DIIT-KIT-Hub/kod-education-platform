import { useLingui } from "@lingui/react/macro";
import { CircleCheck, FileSearch, FileX, LoaderCircle } from "lucide-react";
import { useRef, useState } from "react";
import { sha256 } from "@/shared/signing/formats";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Card } from "@/shared/ui/Card";
import { FileDrop } from "@/shared/ui/FileDrop";

/**
 * Props of {@link LocalFileCheck}.
 */
export interface LocalFileCheckProps {
    /** The SHA-256 of the registered file, in hexadecimal. */
    readonly expected: string;
    /** The size of the registered file in bytes. */
    readonly size: number;
}

/**
 * The outcome of a comparison.
 */
interface Comparison {
    /** The name of the chosen file. */
    readonly name: string;
    /** Where the comparison stands. */
    readonly state: "checking" | "same" | "different" | "unreadable";
}

/**
 * Compares a file of the visitor with the registered one, in their browser: the file is read there and sent nowhere. A file
 * of another size is another file, so a large one is read only when it may be the same.
 * @param props The props.
 * @returns The card.
 */
export function LocalFileCheck({ expected, size }: LocalFileCheckProps) {
    const { t } = useLingui();
    const [comparison, setComparison] = useState<Comparison | null>(null);
    // A second file chosen while the first is being read: only the last answer counts.
    const round = useRef(0);

    /**
     * Compares a file.
     * @param file The file.
     */
    async function compare(file: File): Promise<void> {
        const current = ++round.current;
        const name = file.name;
        setComparison({ name, state: "checking" });
        let state: Comparison["state"];
        try {
            const same = file.size === size && (await sha256(await file.arrayBuffer())) === expected.toLowerCase();
            state = same ? "same" : "different";
        } catch {
            state = "unreadable";
        }

        if (current === round.current) {
            setComparison({ name, state });
        }
    }

    const name = comparison?.name;
    return (
        <Card
            title={t`Перевірте свій файл`}
            subtitle={t`Порівняйте електронний файл, який маєте, з оригіналом, зареєстрованим у кабінеті. Файл не залишає Вашого браузера.`}
        >
            <div className={layout.stack}>
                <FileDrop
                    icon={FileSearch}
                    title={t`Виберіть файл або перетягніть його сюди`}
                    compact={comparison !== null}
                    onFiles={([file]) => {
                        if (file) {
                            void compare(file);
                        }
                    }}
                />
                {comparison?.state === "checking" && (
                    <Alert icon={LoaderCircle} title={t`Порівнюємо…`}>
                        {name}
                    </Alert>
                )}
                {comparison?.state === "same" && (
                    <Alert tone="inverse" icon={CircleCheck} title={t`Це той самий файл`}>
                        {t`«${name}» повністю збігається із зареєстрованим файлом документа.`}
                    </Alert>
                )}
                {comparison?.state === "different" && (
                    <Alert tone="danger" icon={FileX} title={t`Файл відрізняється`}>
                        {t`«${name}» не збігається із зареєстрованим файлом. Порівнюємо з файлом без підписів, тому PDF чи контейнер із доданими підписами теж відрізнятиметься.`}
                    </Alert>
                )}
                {comparison?.state === "unreadable" && (
                    <Alert tone="danger" title={t`Не вдалося прочитати файл`}>
                        {t`Перевірте, чи файл досі на місці, і виберіть його ще раз.`}
                    </Alert>
                )}
            </div>
        </Card>
    );
}
