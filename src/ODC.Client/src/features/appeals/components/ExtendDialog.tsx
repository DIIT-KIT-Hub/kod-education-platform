import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { CalendarClock } from "lucide-react";
import { Controller, useForm } from "react-hook-form";
import { z } from "zod";
import type { RequestExtensionGround } from "@/shared/api/schema";
import { requestExtensionGroundNames } from "@/shared/i18n/display";
import { formatDay, kyivDay } from "@/shared/i18n/format";
import { dayAfter } from "@/shared/lib/deadlines";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { appealsApi } from "@/features/appeals/api/appealsApi";
import { useAppealChange } from "@/features/appeals/hooks/useAppealChange";
import { extensionGrounds, isAfterTerm, lastNoticeDay, maxDecidedByLength, maxNoteLength } from "@/features/appeals/lib/appeals";
import styles from "./appeals.module.css";
import type { AppealChangeProps } from "./AssignDialog";

/**
 * Extends the deadline of an appeal up to the longest one allowed, with the reason and the day the applicant was told. A
 * request also needs its ground, and only a written notice sent in time counts; of an appeal it is known who decided.
 * @param props The props.
 * @returns The dialog.
 */
export function ExtendDialog({ appeal, open, onClose }: AppealChangeProps) {
    const { t } = useLingui();
    const run = useAppealChange();
    const today = kyivDay(new Date());
    const first = dayAfter(appeal.dueOn, 1);
    const last = appeal.rights.extendUntil ?? first;
    const from = formatDay(first);
    const to = formatDay(last);
    const isRequest = appeal.kind === "InformationRequest";
    const noticeBy = appeal.rights.extensionNoticeBy;
    const isNoticeOver = isAfterTerm(today, noticeBy);
    const lastNotice = lastNoticeDay(appeal, today);
    const noticeDay = formatDay(lastNotice);
    const noticeTerm = formatDay(noticeBy);
    const schema = z.object({
        dueOn: z
            .string()
            .min(1, t`Оберіть новий строк.`)
            .refine((day) => day === "" || (day >= first && day <= last), t`Оберіть день від ${from} до ${to}.`),
        informedOn: z
            .string()
            .min(1, isRequest ? t`Вкажіть, коли надіслали повідомлення.` : t`Вкажіть, коли повідомили заявника.`)
            .refine(
                (day) => day === "" || (day >= appeal.receivedOn && day <= lastNotice),
                t`Оберіть день від надходження звернення до ${noticeDay}.`,
            ),
        ground: z.string().refine((ground) => !isRequest || ground !== "", t`Оберіть підставу.`),
        decidedBy: z
            .string()
            .trim()
            .max(maxDecidedByLength)
            .refine((name) => isRequest || name !== "", t`Вкажіть, хто вирішив продовжити строк.`),
        reason: z
            .string()
            .trim()
            .min(1, isRequest ? t`Поясніть, чому потрібно більше часу.` : t`Вкажіть причину.`)
            .max(maxNoteLength, t`Причина не може бути довшою за ${maxNoteLength} символів.`),
    });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { dueOn: "", informedOn: isNoticeOver ? "" : lastNotice, ground: "", decidedBy: "", reason: "" },
    });

    /**
     * Saves the new deadline.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const outcome = await run(
            () =>
                appealsApi.extend(appeal.id, {
                    dueOn: form.dueOn,
                    reason: form.reason,
                    informedOn: form.informedOn,
                    ground: isRequest ? (form.ground as RequestExtensionGround) : null,
                    decidedBy: isRequest ? null : form.decidedBy,
                    revision: appeal.revision,
                }),
            t`Строк продовжено`,
        );
        if (outcome !== "failed") {
            onClose();
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={t`Продовжити строк розгляду?`}
            description={
                isRequest
                    ? t`Спершу надішліть заявнику письмове повідомлення з обґрунтуванням. Кабінет його не надсилає. Найпізніший строк — ${to}.`
                    : t`Спершу повідомте заявника про продовження та його причину. Найпізніший строк — ${to}.`
            }
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                {isNoticeOver && (
                    <Alert title={t`Повідомити про продовження можна було до ${noticeTerm}`}>
                        {t`Якщо повідомлення надіслали вчасно, вкажіть той день. Якщо ні, дайте відповідь на запит якнайшвидше.`}
                    </Alert>
                )}
                {isRequest ? (
                    <Field label={t`Підстава`} required error={formState.errors.ground?.message}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="ground"
                                render={({ field }) => (
                                    <Select
                                        {...ids}
                                        ref={field.ref}
                                        value={field.value}
                                        onChange={field.onChange}
                                        onBlur={field.onBlur}
                                        placeholder={t`Оберіть підставу`}
                                        options={extensionGrounds.map((item) => ({
                                            value: item,
                                            label: t(requestExtensionGroundNames[item]),
                                        }))}
                                    />
                                )}
                            />
                        )}
                    </Field>
                ) : (
                    <Field
                        label={t`Хто вирішив продовжити`}
                        required
                        hint={t`Посада та ім'я керівника або заступника.`}
                        error={formState.errors.decidedBy?.message}
                    >
                        {(ids) => <TextInput {...ids} {...register("decidedBy")} maxLength={maxDecidedByLength} autoComplete="off" />}
                    </Field>
                )}
                <div className={styles.dates}>
                    <Field label={t`Новий строк`} required error={formState.errors.dueOn?.message}>
                        {(ids) => (
                            <Controller
                                control={control}
                                name="dueOn"
                                render={({ field }) => (
                                    <DatePicker {...ids} value={field.value} min={first} max={last} onChange={field.onChange} />
                                )}
                            />
                        )}
                    </Field>
                    <Field
                        label={isRequest ? t`Коли надіслали письмове повідомлення` : t`Коли повідомили заявника`}
                        required
                        error={formState.errors.informedOn?.message}
                    >
                        {(ids) => (
                            <Controller
                                control={control}
                                name="informedOn"
                                render={({ field }) => (
                                    <DatePicker
                                        {...ids}
                                        value={field.value}
                                        min={appeal.receivedOn}
                                        max={lastNotice}
                                        onChange={field.onChange}
                                    />
                                )}
                            />
                        )}
                    </Field>
                </div>
                <Field label={isRequest ? t`Чому так` : t`Причина`} required error={formState.errors.reason?.message}>
                    {(ids) => <Textarea {...ids} {...register("reason")} maxLength={maxNoteLength} />}
                </Field>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={CalendarClock} busy={formState.isSubmitting}>
                        {t`Продовжити строк`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
