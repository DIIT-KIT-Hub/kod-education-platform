import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { FileUp, Save } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { DocumentTemplateDto } from "@/shared/api/schema";
import { formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { FileDrop } from "@/shared/ui/FileDrop";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import {
    documentTemplatesApi,
    maxTemplateBytes,
    maxTemplateName,
    refreshDocumentTemplates,
} from "@/features/documents/api/documentTemplatesApi";

/**
 * Props of {@link TemplateDialog}.
 */
export interface TemplateDialogProps {
    /** The type the template belongs to. */
    readonly typeId: string;
    /** The template being changed, or null for a new one. */
    readonly template: DocumentTemplateDto | null;
    /** Closes the window. */
    readonly onClose: () => void;
}

/**
 * Adds a template of a type or changes one: its name, file and whether authors see it. It is open as long as it is shown.
 * @param props The props.
 * @returns The window.
 */
export function TemplateDialog({ typeId, template, onClose }: TemplateDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [name, setName] = useState(template?.name ?? "");
    const [isActive, setActive] = useState(template?.isActive ?? true);
    const [file, setFile] = useState<File | null>(null);
    const [checked, setChecked] = useState(false);
    const [saving, setSaving] = useState(false);

    /**
     * Takes the chosen file, unless it is no .docx or too large. An empty name becomes that of the file.
     * @param files The chosen files.
     */
    function choose(files: readonly File[]): void {
        const chosen = files[0];
        if (!chosen) {
            return;
        }

        if (!/\.docx$/i.test(chosen.name)) {
            toast(t`Шаблон має бути файлом DOCX.`, { tone: "warning" });
            return;
        }

        if (chosen.size > maxTemplateBytes) {
            toast(t`Файл шаблону більший за 5 МБ. Оберіть менший.`, { tone: "warning" });
            return;
        }

        setFile(chosen);
        if (!name.trim()) {
            setName(chosen.name.replace(/\.docx$/i, "").slice(0, maxTemplateName));
        }
    }

    /**
     * Saves the template and closes the window; what is wrong with its places shows in the list.
     */
    async function save(): Promise<void> {
        setChecked(true);
        const title = name.trim();
        if (!title) {
            return;
        }

        if (!template && !file) {
            toast(t`Оберіть файл шаблону.`, { tone: "warning" });
            return;
        }

        setSaving(true);
        try {
            if (template) {
                await documentTemplatesApi.update(template.id, title, isActive, file);
            } else if (file) {
                await documentTemplatesApi.create(typeId, title, file);
            }

            await refreshDocumentTemplates(queryClient);
            toast(template ? t`Шаблон змінено` : t`Шаблон додано`);
            onClose();
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зберегти шаблон. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setSaving(false);
        }
    }

    return (
        <Dialog
            open
            locked={saving}
            onClose={onClose}
            title={template ? t`Змінити шаблон` : t`Новий шаблон`}
            actions={
                <>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button icon={Save} busy={saving} onClick={() => void save()}>
                        {t`Зберегти шаблон`}
                    </Button>
                </>
            }
        >
            <div className={layout.stack}>
                <FileDrop
                    compact={template !== null}
                    icon={FileUp}
                    accept=".docx"
                    disabled={saving}
                    title={file?.name ?? (template ? t`Замінити файл` : t`Перетягніть файл або натисніть, щоб обрати`)}
                    hint={file ? formatFileSize(file.size) : (template?.fileName ?? t`DOCX до 5 МБ`)}
                    onFiles={choose}
                />
                <Field
                    label={t`Назва шаблону`}
                    required
                    hint={t`Її бачать автори, коли обирають шаблон.`}
                    error={checked && !name.trim() ? t`Вкажіть назву.` : undefined}
                >
                    {(ids) => (
                        <TextInput
                            {...ids}
                            value={name}
                            maxLength={maxTemplateName}
                            disabled={saving}
                            onChange={(event) => setName(event.currentTarget.value)}
                        />
                    )}
                </Field>
                {template && (
                    <Checkbox
                        checked={isActive}
                        disabled={saving}
                        onChange={(event) => setActive(event.currentTarget.checked)}
                        hint={t`Неактивний шаблон не можна обрати для нового документа.`}
                    >
                        {t`Активний`}
                    </Checkbox>
                )}
            </div>
        </Dialog>
    );
}
