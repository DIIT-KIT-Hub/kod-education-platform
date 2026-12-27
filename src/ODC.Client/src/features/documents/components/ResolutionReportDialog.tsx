import { zodResolver } from "@hookform/resolvers/zod";
import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Send, X } from "lucide-react";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { z } from "zod";
import type { ResolutionAnswerDto, ResolutionAssigneeDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Pager } from "@/shared/ui/Pager";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { Textarea } from "@/shared/ui/Textarea";
import { documentListQuery } from "@/features/documents/api/documentsApi";
import { maxAnswers, maxReportLength, resolutionsApi } from "@/features/documents/api/resolutionsApi";
import { useResolutionChange } from "@/features/documents/hooks/useResolutionChange";
import type { ResolutionChangeProps } from "./ResolutionAssigneesDialog";
import picker from "./RouteField.module.css";
import styles from "./Resolutions.module.css";

/** The shortest text the documents are looked for by. */
const minTermLength = 2;

/** How many found documents are shown at once. */
const pageSize = 10;

/**
 * Props of {@link ResolutionReportDialog}.
 */
export interface ResolutionReportDialogProps extends ResolutionChangeProps {
    /** The document the resolution is about. */
    readonly documentId: string;
    /** Whose part is reported about: the user's own, or that of a colleague they stand in for. */
    readonly assignee: ResolutionAssigneeDto;
    /** Whether the user reports for somebody else. */
    readonly instead: boolean;
}

/**
 * The report about a resolution: what was done, and the documents that show it. A returned report is there to be corrected.
 * When the resolution has changed meanwhile, the window stays with what was written.
 * @param props The props.
 * @returns The dialog.
 */
export function ResolutionReportDialog({ resolution, documentId, assignee, instead, open, onClose }: ResolutionReportDialogProps) {
    const { t } = useLingui();
    const run = useResolutionChange();
    const [answers, setAnswers] = useState<readonly ResolutionAnswerDto[]>(assignee.answers);
    const schema = z.object({
        text: z
            .string()
            .trim()
            .min(1, t`Напишіть, що зроблено.`)
            .max(maxReportLength, t`Звіт не може бути довшим за ${maxReportLength} символів.`),
    });
    const { register, handleSubmit, formState } = useForm({
        resolver: zodResolver(schema),
        defaultValues: { text: assignee.reportText ?? "" },
    });
    const absent = assignee.person.fullName;

    /**
     * Sends the report.
     * @param form The form values.
     */
    async function send(form: z.infer<typeof schema>): Promise<void> {
        const body = {
            userId: assignee.person.id,
            text: form.text,
            documentIds: answers.map((answer) => answer.documentId),
            revision: resolution.revision,
        };
        if ((await run(() => resolutionsApi.report(resolution.id, body), t`Звіт надіслано`)) === "saved") {
            onClose();
        }
    }

    return (
        <Dialog
            wide
            open={open}
            onClose={onClose}
            locked={formState.isSubmitting}
            title={t`Звіт про виконання`}
            description={
                instead
                    ? t`Ви звітуєте замість відсутньої людини: ${absent}. У звіті буде вказано Ваше ім'я.`
                    : t`Автор доручення отримає сповіщення та прийме або поверне звіт.`
            }
        >
            <form className={layout.stack} noValidate onSubmit={(event) => void handleSubmit(send)(event)}>
                <Field label={t`Що зроблено`} required error={formState.errors.text?.message}>
                    {(ids) => <Textarea {...ids} {...register("text")} maxLength={maxReportLength} data-initial-focus="" />}
                </Field>
                <AnswerDocuments documentId={documentId} open={open} answers={answers} onChange={setAnswers} />
                <DialogActions>
                    <Button variant="secondary" disabled={formState.isSubmitting} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" icon={Send} busy={formState.isSubmitting}>
                        {t`Надіслати звіт`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}

/**
 * Props of {@link AnswerDocuments}.
 */
interface AnswerDocumentsProps {
    /** The document the resolution is about: it is no answer to itself. */
    readonly documentId: string;
    /** Whether the window is open (a closed one looks for nothing). */
    readonly open: boolean;
    /** The chosen documents. */
    readonly answers: readonly ResolutionAnswerDto[];
    /** Called with the documents from now on. */
    readonly onChange: (answers: readonly ResolutionAnswerDto[]) => void;
}

/**
 * The documents that show what was done, found among those the person sees.
 * @param props The props.
 * @returns The search and the chosen documents.
 */
function AnswerDocuments({ documentId, open, answers, onChange }: AnswerDocumentsProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const [page, setPage] = useState(1);
    const searching = open && term.length >= minTermLength && answers.length < maxAnswers;
    const found = useQuery({
        ...documentListQuery({
            scope: "Accessible",
            search: term,
            exclude: [documentId, ...answers.map((answer) => answer.documentId)],
            page,
            pageSize,
            descending: false,
        }),
        enabled: searching,
    });
    // While the next page loads the former one stays in sight, and it may still hold a document chosen since.
    const candidates = (found.data?.items ?? []).filter((item) => !answers.some((answer) => answer.documentId === item.id));

    return (
        <>
            {answers.length < maxAnswers && (
                <Field
                    label={t`Документи до звіту (необов'язково)`}
                    hint={t`Автор доручення побачить лише ті документи, до яких має доступ.`}
                >
                    {(ids) => (
                        <SearchInput
                            {...ids}
                            labelled
                            value={term}
                            placeholder={t`Назва або номер`}
                            onSearch={(value) => {
                                setTerm(value);
                                setPage(1);
                            }}
                        />
                    )}
                </Field>
            )}
            {searching && found.isPending && <SkeletonList rows={2} media="none" />}
            {searching && found.data && candidates.length === 0 && (
                <p className={picker.noResults} role="status">
                    {t`Документів не знайдено`}
                </p>
            )}
            {searching && candidates.length > 0 && (
                <ul className={picker.results} aria-label={t`Знайдені документи`}>
                    {candidates.map(({ id, registrationNumber, title }) => (
                        <li key={id}>
                            <button
                                type="button"
                                onClick={() => {
                                    onChange([...answers, { documentId: id, registrationNumber, title }]);
                                    setTerm("");
                                }}
                            >
                                <AnswerName number={registrationNumber} title={title} />
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            {searching && found.data && <Pager page={page} pageSize={pageSize} totalCount={found.data.totalCount} onPage={setPage} />}
            {answers.length > 0 && (
                <ul className={styles.chosen} aria-label={t`Документи до звіту`}>
                    {answers.map((answer) => {
                        const { title } = answer;
                        return (
                            <li key={answer.documentId} className={styles.chosenPerson}>
                                <span className={styles.chosenName}>
                                    <AnswerName number={answer.registrationNumber} title={title} />
                                </span>
                                <Button
                                    variant="ghost"
                                    size="sm"
                                    iconOnly
                                    icon={X}
                                    onClick={() => onChange(answers.filter((item) => item.documentId !== answer.documentId))}
                                >
                                    {t`Прибрати документ: ${title}`}
                                </Button>
                            </li>
                        );
                    })}
                </ul>
            )}
        </>
    );
}

/**
 * A document by its title and number.
 * @param props The props.
 * @param props.number The registration number.
 * @param props.title The title.
 * @returns The lines.
 */
function AnswerName({ number, title }: { readonly number: string | null; readonly title: string }) {
    const { t } = useLingui();
    return (
        <span className={styles.answer}>
            <span className={layout.strong}>{title}</span>
            {number && <span className={[layout.textSm, layout.muted].join(" ")}>{t`№ ${number}`}</span>}
        </span>
    );
}
