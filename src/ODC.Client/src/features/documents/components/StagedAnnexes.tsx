import { useLingui } from "@lingui/react/macro";
import { Paperclip } from "lucide-react";
import { formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { Field } from "@/shared/ui/Field";
import { FileDrop } from "@/shared/ui/FileDrop";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { maxAnnexes, maxAnnexTitle } from "@/features/documents/api/annexesApi";
import { fittingFiles, moved, titleOfFile, type StagedAnnex } from "@/features/documents/lib/annexes";
import { AnnexButtons } from "./AnnexButtons";
import styles from "./Annexes.module.css";

/**
 * Props of {@link StagedAnnexes}.
 */
export interface StagedAnnexesProps {
    /** The chosen annexes in their order. */
    readonly annexes: readonly StagedAnnex[];
    /** The accepted file types. */
    readonly accept: string;
    /** Whether the document is being saved. */
    readonly disabled: boolean;
    /** Called with the annexes after a change. */
    readonly onChange: (annexes: readonly StagedAnnex[]) => void;
}

/**
 * The annexes of a document that is not saved yet: files kept in the form and sent right after the document.
 * @param props The props.
 * @returns The section of the editor.
 */
export function StagedAnnexes({ annexes, accept, disabled, onChange }: StagedAnnexesProps) {
    const { t } = useLingui();

    /**
     * Adds the chosen files, each as an annex, and tells what was left out.
     * @param files The files.
     */
    function add(files: readonly File[]): void {
        const { files: fitting, problem } = fittingFiles(files, accept, annexes.length);
        if (problem) {
            toast(t(problem), { tone: "warning" });
        }

        onChange([...annexes, ...fitting.map((file) => ({ key: crypto.randomUUID(), title: titleOfFile(file.name), file }))]);
    }

    return (
        <Card
            title={t`Додатки`}
            subtitle={t`Файли, які проходять маршрут разом із документом. Учасник підписує або погоджує їх усі за один раз.`}
        >
            {annexes.length > 0 && (
                <ol className={styles.list}>
                    {annexes.map((annex, index) => {
                        const place = index + 1;
                        return (
                            <li key={annex.key} className={styles.annex}>
                                <div className={styles.text}>
                                    <Field
                                        label={t`Назва додатка ${place}`}
                                        required
                                        error={annex.title.trim() ? undefined : t`Вкажіть назву додатка.`}
                                    >
                                        {(ids) => (
                                            <TextInput
                                                {...ids}
                                                value={annex.title}
                                                maxLength={maxAnnexTitle}
                                                disabled={disabled}
                                                onChange={(event) => {
                                                    const title = event.currentTarget.value;
                                                    onChange(annexes.map((item) => (item.key === annex.key ? { ...item, title } : item)));
                                                }}
                                            />
                                        )}
                                    </Field>
                                    <span className={[layout.textSm, layout.muted].join(" ")}>
                                        {annex.file.name} · {formatFileSize(annex.file.size)}
                                    </span>
                                </div>
                                <div className={styles.actions}>
                                    <AnnexButtons
                                        title={annex.title}
                                        index={index}
                                        count={annexes.length}
                                        disabled={disabled}
                                        onMove={(by) => onChange(moved(annexes, index, by))}
                                        onRemove={() => onChange(annexes.filter((item) => item.key !== annex.key))}
                                    />
                                </div>
                            </li>
                        );
                    })}
                </ol>
            )}
            {annexes.length < maxAnnexes && (
                <FileDrop
                    compact
                    multiple
                    icon={Paperclip}
                    accept={accept}
                    disabled={disabled}
                    title={t`Додати додатки`}
                    hint={t`Кожен файл стане окремим додатком · до 25 МБ`}
                    onFiles={add}
                />
            )}
        </Card>
    );
}
