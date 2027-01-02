import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { FileCheck2 } from "lucide-react";
import { useState } from "react";
import { useNavigate } from "react-router";
import type { DealRoomOfferDto } from "@/shared/api/schema";
import { fieldsAreRight, fieldsToSend, type FieldValues } from "@/shared/documents/documentFields";
import { DocumentTypeFields } from "@/shared/documents/DocumentTypeFields";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { authorUnitsQuery, dealDocumentTypesQuery, dealsApi } from "@/features/deals/api/dealsApi";
import { useDealChange } from "@/features/deals/hooks/useDealChange";
import { maxDocumentTitle, titleOfOffer } from "@/features/deals/lib/deals";

/**
 * Props of the dialogs that decide on an offered file.
 */
export interface OfferDecisionProps {
    /** The deal. */
    readonly roomId: string;
    /** The file. */
    readonly offer: DealRoomOfferDto;
    /** Closes the dialog. */
    readonly onClose: () => void;
}

/**
 * Accepts an offered file: a draft of the person who accepts is made of it. The members do not see the draft until it is
 * shown or sent. The own fields of the type are asked for at once, since the server makes no document without the
 * required ones.
 * @param props The props.
 * @returns The dialog.
 */
export function AcceptOfferDialog({ roomId, offer, onClose }: OfferDecisionProps) {
    const { t } = useLingui();
    const run = useDealChange();
    const navigate = useNavigate();
    const units = useQuery(authorUnitsQuery);
    const types = useQuery(dealDocumentTypesQuery);
    const [title, setTitle] = useState(titleOfOffer(offer.fileName));
    const [chosenType, setChosenType] = useState("");
    const [chosenUnit, setChosenUnit] = useState("");
    const [values, setValues] = useState<FieldValues>({});
    const [checked, setChecked] = useState(false);
    const [saving, setSaving] = useState(false);
    const unitId = chosenUnit || (units.data?.[0]?.id ?? "");
    const offered = (types.data ?? []).filter((type) => type.isActive);
    const fields = offered.find((type) => type.id === chosenType)?.fields ?? [];

    /**
     * Accepts the file.
     */
    async function save(): Promise<void> {
        setChecked(true);
        if (saving || !title.trim() || !chosenType || !unitId || !fieldsAreRight(fields, values)) {
            return;
        }

        setSaving(true);
        const saved = await run(() =>
            dealsApi.accept(roomId, offer.id, {
                title: title.trim(),
                typeId: chosenType,
                organizationUnitId: unitId,
                fields: fieldsToSend(fields, values),
            }),
        );
        setSaving(false);
        if (saved) {
            const { id } = saved.value;
            toast(t`Файл прийнято, чернетку документа створено`, {
                action: { label: t`Відкрити чернетку`, run: () => void navigate(`/documents/${id}`) },
            });
            onClose();
        }
    }

    return (
        <Dialog
            open
            onClose={onClose}
            locked={saving}
            title={t`Прийняти файл?`}
            description={t`З файлу «${offer.fileName}» буде створено Вашу чернетку. Учасники побачать її, коли Ви її покажете або надішлете.`}
            actions={
                <>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button icon={FileCheck2} busy={saving} onClick={() => void save()}>
                        {t`Прийняти файл`}
                    </Button>
                </>
            }
        >
            <div className={layout.stack}>
                <Field label={t`Назва документа`} required error={checked && !title.trim() ? t`Вкажіть назву документа.` : undefined}>
                    {(ids) => (
                        <TextInput
                            {...ids}
                            value={title}
                            maxLength={maxDocumentTitle}
                            data-initial-focus
                            onChange={(event) => setTitle(event.target.value)}
                        />
                    )}
                </Field>
                <Field label={t`Вид документа`} required error={checked && !chosenType ? t`Оберіть вид документа.` : undefined}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={chosenType}
                            placeholder={t`Оберіть вид`}
                            onChange={setChosenType}
                            options={offered.map(({ id, name }) => ({ value: id, label: name }))}
                        />
                    )}
                </Field>
                <Field label={t`Підрозділ`} required error={checked && !unitId ? t`Оберіть підрозділ.` : undefined}>
                    {(ids) => (
                        <Select
                            {...ids}
                            value={unitId}
                            placeholder={t`Оберіть підрозділ`}
                            onChange={setChosenUnit}
                            options={(units.data ?? []).map(({ id, name }) => ({ value: id, label: name }))}
                        />
                    )}
                </Field>
                <DocumentTypeFields fields={fields} values={values} checked={checked} onChange={setValues} wideClass={undefined} />
            </div>
        </Dialog>
    );
}
