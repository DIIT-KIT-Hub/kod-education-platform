import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { ClipboardList } from "lucide-react";
import { Controller, useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import type { ResolutionDto } from "@/shared/api/schema";
import { formatDay, kyivDay } from "@/shared/i18n/format";
import { dayAfter } from "@/shared/lib/deadlines";
import { useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Textarea } from "@/shared/ui/Textarea";
import { maxDaysAhead, maxTextLength, resolutionsApi } from "@/features/documents/api/resolutionsApi";
import { useResolutionChange } from "@/features/documents/hooks/useResolutionChange";
import { ResolutionDueWay, WorkingDaysField, type DueWay } from "./ResolutionDueWay";
import { ResolutionPeople, toRequest, type ChosenPerson } from "./ResolutionPeople";

/**
 * Props of {@link ResolutionDialog}.
 */
export interface ResolutionDialogProps {
    /** The document. */
    readonly documentId: string;
    /** The resolution a part of which is handed on; null for a new one. */
    readonly parent: ResolutionDto | null;
    /** Whether the type of the document asks for the author's signature: its people get the resolution once it is signed. */
    readonly requiresSignature: boolean;
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Called when it is to close. */
    readonly onClose: () => void;
}

/**
 * The form of a resolution: what is to be done, by whom and until when.
 * @param props The props.
 * @returns The dialog.
 */
export function ResolutionDialog({ documentId, parent, requiresSignature, open, onClose }: ResolutionDialogProps) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const run = useResolutionChange();
    const today = kyivDay(new Date());
    const latest = parent?.dueOn ?? dayAfter(today, maxDaysAhead);
    // A part handed on once the main resolution is overdue takes its day, which is over.
    const overdue = latest < today;
    const parentDay = formatDay(parent?.dueOn);
    const schema = z
        .object({
            text: z
                .string()
                .trim()
                .min(1, t`Напишіть, що потрібно зробити.`)
                .max(maxTextLength, t`Текст не може бути довшим за ${maxTextLength} символів.`),
            people: z
                .array(z.custom<ChosenPerson>())
                .min(1, t`Додайте хоча б одну людину.`)
                .refine(
                    (people) => people.length === 0 || people.some((person) => person.part === "Responsible"),
                    t`Оберіть відповідальну людину.`,
                ),
            dueWay: z.enum(["day", "workingDays"]),
            dueOn: z.string(),
            workingDays: z.number().optional(),
            isControlled: z.boolean(),
        })
        .superRefine((form, context) => {
            if (form.dueWay === "workingDays") {
                if (form.workingDays === undefined) {
                    context.addIssue({ code: "custom", path: ["workingDays"], message: t`Вкажіть кількість робочих днів.` });
                }
            } else if (form.dueOn !== "" && (form.dueOn < today || form.dueOn > latest)) {
                context.addIssue({
                    code: "custom",
                    path: ["dueOn"],
                    message: t`Оберіть день від сьогодні до найпізнішого дозволеного.`,
                });
            }
        });
    const { control, register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: {
            text: "",
            people: [] as ChosenPerson[],
            dueOn: "",
            dueWay: "day" as DueWay,
            isControlled: parent?.isControlled ?? false,
        },
    });
    const dueWay = useWatch({ control, name: "dueWay" });

    /**
     * Saves the resolution.
     * @param form The form values.
     */
    async function save(form: z.infer<typeof schema>): Promise<void> {
        const body = {
            text: form.text,
            dueOn: form.dueWay === "day" ? form.dueOn || null : null,
            isControlled: form.isControlled,
            assignees: toRequest(form.people),
            ...(form.dueWay === "workingDays" && form.workingDays !== undefined ? { workingDays: form.workingDays } : {}),
        };
        const drafted = t`Чернетку збережено. Підпишіть доручення, щоб надіслати його виконавцям`;
        const outcome = await (parent
            ? run(() => resolutionsApi.delegate(parent.id, body), requiresSignature ? drafted : t`Доручення передано`)
            : run(() => resolutionsApi.create(documentId, body), requiresSignature ? drafted : t`Доручення надіслано виконавцям`));
        if (outcome === "saved") {
            onClose();
        }
    }

    return (
        <Dialog
            wide
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={parent ? t`Передати частину доручення` : t`Нове доручення`}
            description={
                parent
                    ? t`Ви й далі відповідаєте за основне доручення. Звіти за переданою частиною прийматимете Ви.`
                    : t`Виконавці отримають сповіщення й доступ до документа.`
            }
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(save)(event)}>
                {requiresSignature && (
                    <Alert>{t`Для цього виду документів доручення підписує автор. Виконавці отримають його після Вашого підпису.`}</Alert>
                )}
                <Field label={t`Що потрібно зробити`} required error={formState.errors.text?.message}>
                    {(ids) => <Textarea {...ids} {...register("text")} maxLength={maxTextLength} data-initial-focus="" />}
                </Field>
                <Controller
                    control={control}
                    name="people"
                    render={({ field, fieldState }) => (
                        <ResolutionPeople
                            people={field.value}
                            onChange={field.onChange}
                            authorId={user.id}
                            error={fieldState.error?.message}
                        />
                    )}
                />
                {overdue ? (
                    <p className={[layout.textSm, layout.muted].join(" ")}>{t`Строк буде як в основного доручення: ${parentDay}.`}</p>
                ) : (
                    <Controller
                        control={control}
                        name="dueWay"
                        render={({ field }) => <ResolutionDueWay value={field.value} onChange={field.onChange} />}
                    />
                )}
                {!overdue && dueWay === "workingDays" && (
                    <Controller
                        control={control}
                        name="workingDays"
                        render={({ field, fieldState }) => (
                            <WorkingDaysField
                                value={field.value}
                                onChange={field.onChange}
                                error={fieldState.error?.message}
                            />
                        )}
                    />
                )}
                {!overdue && dueWay === "day" && (
                    <Field
                        label={t`Строк виконання (необов'язково)`}
                        error={formState.errors.dueOn?.message}
                        hint={
                            parent?.dueOn
                                ? t`Не пізніше ${parentDay}. Якщо строк не вказати, діятиме строк основного доручення.`
                                : t`Останній день, до кінця якого потрібно відзвітувати.`
                        }
                    >
                        {(ids) => (
                            <Controller
                                control={control}
                                name="dueOn"
                                render={({ field }) => (
                                    <DatePicker {...ids} value={field.value} min={today} max={latest} onChange={field.onChange} />
                                )}
                            />
                        )}
                    </Field>
                )}
                <Checkbox
                    {...register("isControlled")}
                    hint={t`Доручення буде на сторінці «Контроль виконання», а Ви отримаєте сповіщення, якщо його прострочать.`}
                >
                    {t`Взяти на контроль`}
                </Checkbox>
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={ClipboardList} busy={formState.isSubmitting}>
                        {parent ? t`Передати` : t`Дати доручення`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
