import { useLingui } from "@lingui/react/macro";
import { FileUp, Save, TriangleAlert } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { AnnexDto, DocumentTypeOptionDto } from "@/shared/api/schema";
import { formatFileSize } from "@/shared/i18n/format";
import { useReveal } from "@/shared/lib/reveal";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { FileDrop } from "@/shared/ui/FileDrop";
import { Select } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { annexesApi, maxAnnexTitle } from "@/features/documents/api/annexesApi";
import { fittingFiles } from "@/features/documents/lib/annexes";
import { fieldsAreRight, fieldsToSend, type FieldValues } from "@/shared/documents/documentFields";
import { isStaleChange } from "@/shared/lib/staleChange";
import { DocumentTypeFields } from "@/shared/documents/DocumentTypeFields";
import { StaleChange } from "@/shared/ui/StaleChange";

/**
 * Props of {@link AnnexDialog}.
 */
export interface AnnexDialogProps {
    /** The main document. */
    readonly documentId: string;
    /** The annex as it is now. */
    readonly annex: AnnexDto;
    /** The types of documents of the organization. */
    readonly types: readonly DocumentTypeOptionDto[];
    /** The accepted file types. */
    readonly accept: string;
    /** Whether the window is shown. */
    readonly open: boolean;
    /** Reads the annexes again after the change. */
    readonly onSaved: () => Promise<void>;
    /** Opens the window anew with the annex as the server has it now. */
    readonly onReload: () => Promise<void>;
    /** Closes the window. */
    readonly onClose: () => void;
}

/**
 * Changes an annex: its title, type with the type's own fields, and file.
 * @param props The props.
 * @returns The window.
 */
export function AnnexDialog({ documentId, annex, types, accept, open, onSaved, onReload, onClose }: AnnexDialogProps) {
    const { t } = useLingui();
    const [title, setTitle] = useState(annex.title);
    const [typeId, setTypeId] = useState(annex.type.id);
    const [values, setValues] = useState<FieldValues>(() => Object.fromEntries(annex.fields.map(({ key, value }) => [key, value])));
    const [file, setFile] = useState<File | null>(null);
    const [checked, setChecked] = useState(false);
    const [saving, setSaving] = useState(false);
    // Counts the refusals of a change made from an earlier revision, so each one brings the explanation into view.
    const [stale, setStale] = useState(0);
    const staleNotice = useReveal(stale);
    const fields = types.find((type) => type.id === typeId)?.fields ?? [];
    const options = types
        .filter((type) => type.isActive || type.id === annex.type.id)
        .map((type) => ({ value: type.id, label: type.name }));
    if (!options.some((option) => option.value === annex.type.id)) {
        options.unshift({ value: annex.type.id, label: annex.type.name });
    }

    /**
     * Takes a new file, unless its type or size does not fit.
     * @param files The chosen files.
     */
    function choose(files: readonly File[]): void {
        const { files: fitting, problem } = fittingFiles(files.slice(0, 1), accept, 0);
        if (problem) {
            toast(t(problem), { tone: "warning" });
        }

        setFile(fitting[0] ?? null);
    }

    /**
     * Saves the change and closes the window.
     */
    async function save(): Promise<void> {
        setChecked(true);
        if (!title.trim() || !fieldsAreRight(fields, values)) {
            return;
        }

        setSaving(true);
        try {
            await annexesApi.update(documentId, annex.id, {
                revision: annex.revision ?? 0,
                title: title.trim(),
                description: annex.description,
                typeId,
                fields: fieldsToSend(fields, values),
                file,
            });
            toast(t`Додаток змінено`);
            await onSaved();
            onClose();
        } catch (failure) {
            if (isStaleChange(failure)) {
                setStale((count) => count + 1);
                return;
            }

            toast(describeError(failure, t`Не вдалося змінити додаток. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setSaving(false);
        }
    }

    return (
        <Dialog
            open={open}
            locked={saving}
            onClose={onClose}
            title={t`Змінити додаток`}
            actions={
                <>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button icon={Save} busy={saving} onClick={() => void save()}>
                        {t`Зберегти додаток`}
                    </Button>
                </>
            }
        >
            <div className={layout.stack}>
                {stale > 0 && (
                    <div ref={staleNotice}>
                        <StaleChange title={t`Додаток змінено в іншому місці`} onLoad={onReload} />
                    </div>
                )}
                <Field label={t`Назва додатка`} required error={checked && !title.trim() ? t`Вкажіть назву додатка.` : undefined}>
                    {(ids) => (
                        <TextInput
                            {...ids}
                            value={title}
                            maxLength={maxAnnexTitle}
                            onChange={(event) => setTitle(event.currentTarget.value)}
                        />
                    )}
                </Field>
                <Field label={t`Вид документа`} required>
                    {(ids) => <Select {...ids} value={typeId} onChange={setTypeId} options={options} />}
                </Field>
                <DocumentTypeFields fields={fields} values={values} checked={checked} onChange={setValues} wideClass={undefined} />
                {annex.isReceived ? (
                    <Alert title={t`Файл не змінюється`}>
                        {t`Він надійшов разом із вхідним документом, тому його не можна ні замінити, ні прибрати.`}
                    </Alert>
                ) : (
                    <FileDrop
                        compact
                        icon={FileUp}
                        accept={accept}
                        disabled={saving}
                        title={file?.name ?? t`Замінити файл`}
                        hint={file ? formatFileSize(file.size) : annex.file.fileName}
                        onFiles={choose}
                    />
                )}
                {file && annex.signedCount > 0 && (
                    <Alert tone="danger" icon={TriangleAlert} title={t`Підписи цього додатка буде анульовано`}>
                        {t`Їх накладено на попередній файл. Підписанти підписуватимуть новий.`}
                    </Alert>
                )}
            </div>
        </Dialog>
    );
}
