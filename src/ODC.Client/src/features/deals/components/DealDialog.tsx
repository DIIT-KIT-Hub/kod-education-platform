import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useState } from "react";
import { Controller, useForm } from "react-hook-form";
import { useNavigate } from "react-router";
import { z } from "zod";
import { describeError } from "@/shared/api/problem";
import type { DealRoomCounterpartyDto, DealRoomDto } from "@/shared/api/schema";
import { useEditedRecord, useTouched } from "@/shared/lib/editedRecord";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { EditedRecord, readAgain, StaleRecord } from "@/shared/ui/EditedRecord";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { dealQuery, dealsApi, dealUnitsQuery, refreshDeals } from "@/features/deals/api/dealsApi";
import { maxDealDescription, maxDealName } from "@/features/deals/lib/deals";
import { CounterpartiesField } from "./CounterpartiesField";

/**
 * Props of {@link DealDialog}.
 */
export interface DealDialogProps {
    /** The deal being changed; null for a new one. */
    readonly deal: DealRoomDto | null;
    /** Closes the dialog. */
    readonly onClose: () => void;
}

/**
 * Creates a deal or changes its name, description and counterparties. A new one opens once it is created.
 * @param props The props.
 * @returns The dialog.
 */
export function DealDialog({ deal, onClose }: DealDialogProps) {
    const { t } = useLingui();
    const { refetch } = useQuery({ ...dealQuery(deal?.id ?? ""), enabled: false });
    return (
        <Dialog
            open
            onClose={onClose}
            title={deal ? t`Змінити угоду` : t`Нова угода`}
            description={
                deal
                    ? undefined
                    : t`Ви станете її ведучим: додасте документи й людей, зокрема з інших організацій. Чат угоди з'явиться одразу.`
            }
        >
            <EditedRecord latest={deal} reload={() => readAgain(refetch, (latest) => latest)}>
                {(record) => <DealForm deal={record} onClose={onClose} />}
            </EditedRecord>
        </Dialog>
    );
}

/**
 * The form of a deal.
 * @param props The props.
 * @returns The form.
 */
function DealForm({ deal, onClose }: DealDialogProps) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const edited = useEditedRecord();
    const units = useQuery({ ...dealUnitsQuery, enabled: deal === null });
    const before = deal?.counterparties ?? [];
    const [counterparties, setCounterparties] = useState<readonly DealRoomCounterpartyDto[]>(before);
    const schema = z.object({
        name: z
            .string()
            .trim()
            .min(1, t`Вкажіть назву угоди.`)
            .max(maxDealName),
        description: z.string().trim().max(maxDealDescription),
        unitId: z.string(),
    });
    const { register, control, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { name: deal?.name ?? "", description: deal?.description ?? "", unitId: "" },
    });
    const { errors, isDirty, isSubmitting } = formState;
    useTouched(() => isDirty || counterparties !== before);

    /**
     * Saves the deal.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const body = { name: form.name, description: form.description || null, counterpartyIds: counterparties.map(({ id }) => id) };
        try {
            if (deal) {
                await dealsApi.update(deal.id, { ...body, revision: deal.revision });
                toast(t`Угоду змінено`);
                await refreshDeals(queryClient);
                onClose();
                return;
            }

            const { id } = await dealsApi.create({ ...body, organizationUnitId: form.unitId || null });
            toast(t`Угоду створено`);
            await navigate(`/deals/${id}`);
            await refreshDeals(queryClient);
        } catch (failure) {
            if (edited?.refused(failure)) {
                return;
            }

            toast(describeError(failure, t`Не вдалося зберегти угоду. Спробуйте ще раз.`), { tone: "error" });
        }
    }

    return (
        <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
            <StaleRecord title={t`Угоду змінено в іншому місці`} />
            <Field label={t`Назва угоди`} hint={t`Її бачать усі учасники, гості теж.`} required error={errors.name?.message}>
                {(ids) => <TextInput {...ids} {...register("name")} maxLength={maxDealName} autoComplete="off" data-initial-focus />}
            </Field>
            <Field
                label={t`Опис`}
                hint={t`Про що угода та що треба зробити. Його бачать усі учасники.`}
                error={errors.description?.message}
            >
                {(ids) => <Textarea {...ids} {...register("description")} maxLength={maxDealDescription} />}
            </Field>
            {(units.data?.length ?? 0) > 1 && (
                <Field label={t`Підрозділ, що веде угоду`} hint={t`Угоду бачитиме й той, хто веде угоди цього підрозділу.`}>
                    {(ids) => (
                        <Controller
                            control={control}
                            name="unitId"
                            render={({ field }) => (
                                <Select
                                    {...ids}
                                    ref={field.ref}
                                    value={field.value}
                                    onChange={field.onChange}
                                    onBlur={field.onBlur}
                                    options={[
                                        { value: "", label: t`Підрозділ моєї посади` },
                                        ...(units.data ?? []).map(({ id, name }) => ({ value: id, label: name })),
                                    ]}
                                />
                            )}
                        />
                    )}
                </Field>
            )}
            <CounterpartiesField counterparties={counterparties} onChange={setCounterparties} />
            <DialogActions>
                <Button variant="secondary" disabled={isSubmitting} onClick={onClose}>
                    {t`Скасувати`}
                </Button>
                <Button type="submit" icon={Save} busy={isSubmitting}>
                    {deal ? t`Зберегти зміни` : t`Створити угоду`}
                </Button>
            </DialogActions>
        </form>
    );
}
