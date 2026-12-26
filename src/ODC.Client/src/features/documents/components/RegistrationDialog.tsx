import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState, type SubmitEvent } from "react";
import { ApiError, describeError } from "@/shared/api/problem";
import type { DocumentListItemDto, DocumentRegistrationStateDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Dialog, DialogActions } from "@/shared/ui/Dialog";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { toast } from "@/shared/ui/Toast";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { registrationApi } from "@/features/documents/api/registrationApi";
import { factsOf, factsProblems, factsToSend, noFacts } from "@/features/documents/lib/registration";
import { AnsweredDocumentField } from "./AnsweredDocumentField";
import { RegistrationFactsFields } from "./RegistrationFactsFields";

/**
 * Props of {@link RegistrationDialog}.
 */
export interface RegistrationDialogProps {
    /** The document. */
    readonly documentId: string;
    /** What the journal says of it: a registered one changes its facts, another one is registered. */
    readonly state: DocumentRegistrationStateDto;
    /** Whether the window is open. */
    readonly open: boolean;
    /** Closes it. */
    readonly onClose: () => void;
}

/**
 * Registers a document in a journal, or changes what the journal says of a registered one. The index and the date are the
 * journal's: they are given once.
 * @param props The props.
 * @returns The window.
 */
export function RegistrationDialog({ documentId, state, open, onClose }: RegistrationDialogProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const form = useRef<HTMLFormElement>(null);
    const { registration, journals } = state;
    const [journalId, setJournalId] = useState(state.suggestedJournalId ?? journals[0]?.id ?? "");
    const [facts, setFacts] = useState(() => (registration ? factsOf(registration) : noFacts));
    const [answered, setAnswered] = useState<DocumentListItemDto | null>(null);
    const [checked, setChecked] = useState(false);
    const [refusals, setRefusals] = useState(0);
    const [saving, setSaving] = useState(false);
    const flow = registration?.flow ?? journals.find((journal) => journal.id === journalId)?.flow ?? "Internal";

    // A refused save takes the focus to the first wrong field, once the fields are marked.
    useEffect(() => {
        if (refusals > 0) {
            form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
        }
    }, [refusals]);

    /**
     * Registers the document or saves the facts.
     */
    async function save(): Promise<void> {
        if (Object.keys(factsProblems(facts, flow)).length > 0) {
            setChecked(true);
            setRefusals((count) => count + 1);
            return;
        }

        const body = factsToSend(facts, flow);
        setSaving(true);
        try {
            await (registration
                ? registrationApi.change(documentId, body)
                : registrationApi.register(documentId, {
                      journalId,
                      facts: body,
                      answersDocumentId: flow === "Outgoing" ? (answered?.id ?? null) : null,
                  }));
            onClose();
            toast(registration ? t`Відомості реєстрації збережено` : t`Документ зареєстровано`);
            await refreshDocuments(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зареєструвати документ. Спробуйте ще раз.`), { tone: "error" });
            if (failure instanceof ApiError && failure.code === "concurrency") {
                onClose();
                await refreshDocuments(queryClient);
            }
        } finally {
            setSaving(false);
        }
    }

    return (
        <Dialog
            open={open}
            onClose={onClose}
            locked={saving}
            wide
            title={registration ? t`Змінити відомості реєстрації?` : t`Зареєструвати документ?`}
            description={
                registration
                    ? t`Індекс і дата реєстрації не змінюються.`
                    : t`Документ отримає наступний індекс журналу й сьогоднішню дату. Змінити їх потім не можна.`
            }
        >
            <form
                ref={form}
                className={layout.stack}
                noValidate
                onSubmit={(event: SubmitEvent<HTMLFormElement>) => {
                    event.preventDefault();
                    void save();
                }}
            >
                {!registration && (
                    <Field label={t`Журнал реєстрації`} required>
                        {(ids) => (
                            <Select
                                {...ids}
                                value={journalId}
                                onChange={setJournalId}
                                options={journals.map((journal) => ({ value: journal.id, label: journal.name }))}
                            />
                        )}
                    </Field>
                )}
                <RegistrationFactsFields flow={flow} facts={facts} checked={checked} onChange={setFacts} />
                {!registration && flow === "Outgoing" && (
                    <AnsweredDocumentField documentId={documentId} document={answered} onChange={setAnswered} />
                )}
                <DialogActions>
                    <Button variant="secondary" disabled={saving} onClick={onClose}>
                        {t`Скасувати`}
                    </Button>
                    <Button type="submit" busy={saving}>
                        {registration ? t`Зберегти` : t`Зареєструвати`}
                    </Button>
                </DialogActions>
            </form>
        </Dialog>
    );
}
