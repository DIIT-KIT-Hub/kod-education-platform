import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, BookMarked, FileUp } from "lucide-react";
import { useRef, useState, type SubmitEvent } from "react";
import { flushSync } from "react-dom";
import { useNavigate } from "react-router";
import { ApiError, describeError } from "@/shared/api/problem";
import type { DocumentTypeOptionDto, IncomingOptionsDto } from "@/shared/api/schema";
import { formatFileSize, kyivDay } from "@/shared/i18n/format";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Field } from "@/shared/ui/Field";
import { FileDrop } from "@/shared/ui/FileDrop";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { refreshDocuments } from "@/features/documents/api/documentsApi";
import { documentTypesQuery } from "@/features/documents/api/documentTypesApi";
import { incomingOptionsQuery, registrationApi } from "@/features/documents/api/registrationApi";
import { AnsweredNote } from "@/features/documents/components/AnsweredNote";
import { CaptureStatus } from "@/features/documents/components/CaptureStatus";
import { CounterpartyCodeNote } from "@/features/documents/components/CounterpartyCodeNote";
import { CaptureProposal } from "@/features/documents/components/CaptureProposal";
import { DocumentTypeFields } from "@/features/documents/components/DocumentTypeFields";
import { DuplicateWarning } from "@/features/documents/components/DuplicateWarning";
import { RegistrationFactsFields } from "@/features/documents/components/RegistrationFactsFields";
import { TagsField } from "@/features/documents/components/TagsField";
import { TypeFieldProposal } from "@/features/documents/components/TypeFieldProposal";
import { TypeProposal } from "@/features/documents/components/TypeProposal";
import { useCapture } from "@/features/documents/hooks/useCapture";
import { within } from "@/features/documents/lib/capture";
import { accept, fileProblem } from "@/features/documents/lib/documentFiles";
import { fieldsAreRight, fieldsToSend, type FieldValues } from "@/features/documents/lib/documentFields";
import {
    factsProblems,
    factsToSend,
    maxCorrespondentLength,
    maxCorrespondentNumberLength,
    noFacts,
} from "@/features/documents/lib/registration";
import styles from "./documents.module.css";

/** The address the form leads back to. */
const listAddress = "/documents/journals";

/** The longest title (matches Document.TitleMaxLength). */
const maxTitleLength = 300;

/**
 * Registers a document the organization received: its scanned file, the correspondent and the journal.
 * @returns The page.
 */
export function IncomingDocumentPage() {
    const { t } = useLingui();
    const options = useQuery(incomingOptionsQuery);
    const types = useQuery(documentTypesQuery);
    if (options.isPending || types.isPending) {
        return <SkeletonPage variant="form" />;
    }

    if (options.data && types.data && options.data.journals.length > 0 && options.data.units.length > 0) {
        return <IncomingForm options={options.data} types={types.data.filter((type) => type.isActive)} />;
    }

    return (
        <>
            <PageHeader title={t`Вхідний документ`} breadcrumbs={[{ text: t`Журнали реєстрації`, to: listAddress }]} />
            {options.data && (
                <Card>
                    <EmptyState
                        icon={BookMarked}
                        title={t`Немає журналу для вхідних документів`}
                        text={t`Адміністратор організації має створити або ввімкнути журнал вхідних документів для Вашого підрозділу.`}
                    >
                        <ButtonLink to={listAddress} icon={ArrowLeft}>
                            {t`До журналів`}
                        </ButtonLink>
                    </EmptyState>
                </Card>
            )}
        </>
    );
}

/**
 * Props of {@link IncomingForm}.
 */
interface IncomingFormProps {
    /** The units and the journals of the registrar. */
    readonly options: IncomingOptionsDto;
    /** The types a new document may have. */
    readonly types: readonly DocumentTypeOptionDto[];
}

/**
 * The form of a received document.
 * @param props The props.
 * @returns The form.
 */
function IncomingForm({ options, types }: IncomingFormProps) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [params] = useViewParams();
    const form = useRef<HTMLFormElement>(null);
    const saved = useRef(false);
    const asked = options.journals.find((journal) => journal.id === params.get("journal"));
    const [journalId, setJournalId] = useState(asked?.id ?? options.journals[0]?.id ?? "");
    const [chosenUnit, setChosenUnit] = useState("");
    const [title, setTitle] = useState("");
    const [typeId, setTypeId] = useState("");
    const [fieldValues, setFieldValues] = useState<FieldValues>({});
    const [tags, setTags] = useState<readonly string[]>([]);
    const [facts, setFacts] = useState(noFacts);
    const [file, setFile] = useState<File | null>(null);
    const [checked, setChecked] = useState(false);
    const [saving, setSaving] = useState(false);
    // What the file says. It reaches the form only by the buttons under the fields, never by itself.
    const reading = useCapture();

    const journal = options.journals.find((item) => item.id === journalId);
    // A journal of some units registers only their documents.
    const units = options.units.filter((unit) => !journal?.unitIds.length || journal.unitIds.includes(unit.id));
    const unitId = units.some((unit) => unit.id === chosenUnit) ? chosenUnit : (units[0]?.id ?? "");
    const typeFields = types.find((type) => type.id === typeId)?.fields ?? [];
    const dirty = file !== null || title !== "" || typeId !== "" || tags.length > 0 || facts !== noFacts;
    useUnsavedChanges(() => dirty && !saved.current);

    /**
     * Takes a chosen file after checking its type and size; a form without a title is named by it.
     * @param files The chosen files.
     */
    function choose(files: readonly File[]): void {
        const chosen = files[0];
        if (!chosen) {
            return;
        }

        const problem = fileProblem(chosen);
        if (problem) {
            toast(t(problem), { tone: "warning" });
            return;
        }

        setFile(chosen);
        reading.read({ kind: "incoming", file: chosen });
        if (!title.trim()) {
            setTitle(chosen.name.replace(/\.[^.]+$/, "").slice(0, maxTitleLength));
        }
    }

    /**
     * Registers the document and opens its card.
     */
    async function save(): Promise<void> {
        const wrong =
            title.trim() === "" ||
            typeId === "" ||
            unitId === "" ||
            !fieldsAreRight(typeFields, fieldValues) ||
            Object.keys(factsProblems(facts, "Incoming")).length > 0;
        if (wrong || file === null) {
            // The marks must be on the page before the focus looks for them.
            flushSync(() => setChecked(true));
            form.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
            if (file === null) {
                toast(t`Оберіть файл документа.`, { tone: "warning" });
            }

            return;
        }

        setSaving(true);
        try {
            const id = await registrationApi.receive({
                title: title.trim(),
                typeId,
                organizationUnitId: unitId,
                journalId,
                fields: fieldsToSend(typeFields, fieldValues),
                tags: [...tags],
                ...factsToSend(facts, "Incoming"),
                file,
            });
            saved.current = true;
            await refreshDocuments(queryClient);
            toast(t`Документ зареєстровано`);
            await navigate(`/documents/${id}`, { replace: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зареєструвати документ. Спробуйте ще раз.`), { tone: "error" });
            if (failure instanceof ApiError && failure.code === "registration_duplicate") {
                // The warning above the facts names the earlier registration.
                await queryClient.invalidateQueries({ queryKey: ["documents", "registration", "duplicate"] });
            }
        } finally {
            setSaving(false);
        }
    }

    return (
        <>
            <PageHeader
                title={t`Вхідний документ`}
                subtitle={t`Документ отримає наступний індекс журналу й сьогоднішню дату.`}
                breadcrumbs={[{ text: t`Журнали реєстрації`, to: listAddress }, { text: t`Вхідний документ` }]}
            />
            <form
                ref={form}
                className={layout.split}
                noValidate
                onSubmit={(event: SubmitEvent<HTMLFormElement>) => {
                    event.preventDefault();
                    void save();
                }}
            >
                <div className={layout.stackLg}>
                    <Card title={t`Файл документа`}>
                        <FileDrop
                            icon={FileUp}
                            accept={accept}
                            title={file?.name ?? t`Перетягніть файл або натисніть, щоб обрати`}
                            hint={file ? formatFileSize(file.size) : t`Скан або електронний документ · PDF, JPG, DOCX та інші · до 25 МБ.`}
                            onFiles={choose}
                        />
                        <CaptureStatus reading={reading} />
                    </Card>
                    <Card title={t`Кореспонденція`}>
                        <div className={layout.stack}>
                            <DuplicateWarning facts={facts} />
                            <RegistrationFactsFields
                                flow="Incoming"
                                facts={facts}
                                checked={checked}
                                onChange={setFacts}
                                below={{
                                    correspondent: (
                                        <>
                                            <CaptureProposal
                                                reading={reading}
                                                slot="correspondent"
                                                field="Counterparty"
                                                label={t`Кореспондент`}
                                                current={facts.correspondentName}
                                                textOf={within(maxCorrespondentLength)}
                                                onTake={(correspondentName, { counterpartyId }) =>
                                                    setFacts({ ...facts, correspondentName, correspondentId: counterpartyId })
                                                }
                                            />
                                            {facts.correspondentName === "" && <CounterpartyCodeNote reading={reading} />}
                                        </>
                                    ),
                                    number: (
                                        <CaptureProposal
                                            reading={reading}
                                            slot="number"
                                            field="Number"
                                            label={t`Номер кореспондента`}
                                            current={facts.correspondentNumber}
                                            textOf={within(maxCorrespondentNumberLength)}
                                            onTake={(correspondentNumber) => setFacts({ ...facts, correspondentNumber })}
                                        />
                                    ),
                                    date: (
                                        <CaptureProposal
                                            reading={reading}
                                            slot="date"
                                            field="Date"
                                            label={t`Дата кореспондента`}
                                            current={facts.correspondentDate}
                                            // A letter of tomorrow cannot be registered today.
                                            textOf={({ value }) => (value <= kyivDay(new Date()) ? value : null)}
                                            onTake={(correspondentDate) => setFacts({ ...facts, correspondentDate })}
                                        />
                                    ),
                                }}
                            />
                            <AnsweredNote reading={reading} />
                        </div>
                    </Card>
                    <Card title={t`Відомості про документ`}>
                        <div className={styles.formGrid}>
                            <Field
                                label={t`Назва документа`}
                                required
                                error={checked && title.trim() === "" ? t`Вкажіть назву.` : undefined}
                                className={styles.full}
                            >
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        value={title}
                                        maxLength={maxTitleLength}
                                        autoComplete="off"
                                        onChange={(event) => setTitle(event.target.value)}
                                    />
                                )}
                            </Field>
                            <Field
                                label={t`Вид документа`}
                                required
                                error={checked && typeId === "" ? t`Оберіть вид документа.` : undefined}
                            >
                                {(ids) => (
                                    <>
                                        <Select
                                            {...ids}
                                            value={typeId}
                                            placeholder={t`Оберіть вид`}
                                            onChange={setTypeId}
                                            options={types.map((type) => ({ value: type.id, label: type.name }))}
                                        />
                                        <TypeProposal
                                            reading={reading}
                                            offered={types.map((type) => type.id)}
                                            current={typeId}
                                            isChosen={typeId !== ""}
                                            onTake={setTypeId}
                                        />
                                    </>
                                )}
                            </Field>
                            <DocumentTypeFields
                                fields={typeFields}
                                values={fieldValues}
                                checked={checked}
                                onChange={setFieldValues}
                                wideClass={styles.full}
                                below={(field) => (
                                    <TypeFieldProposal reading={reading} field={field} values={fieldValues} onChange={setFieldValues} />
                                )}
                            />
                            <TagsField
                                label={t`Теги`}
                                hint={t`Слова, за якими документ легко знайти в реєстрі. Після кожного натисніть Enter.`}
                                tags={tags}
                                onChange={setTags}
                                className={styles.full}
                            />
                        </div>
                    </Card>
                </div>
                <Card title={t`Реєстрація`}>
                    <div className={layout.stack}>
                        <Field label={t`Журнал реєстрації`} required>
                            {(ids) => (
                                <Select
                                    {...ids}
                                    value={journalId}
                                    onChange={setJournalId}
                                    options={options.journals.map((item) => ({ value: item.id, label: item.name }))}
                                />
                            )}
                        </Field>
                        <Field
                            label={t`Підрозділ`}
                            required
                            hint={t`Кому належить документ.`}
                            error={checked && unitId === "" ? t`У цьому журналі немає Ваших підрозділів. Оберіть інший журнал.` : undefined}
                        >
                            {(ids) => (
                                <Select
                                    {...ids}
                                    value={unitId}
                                    onChange={setChosenUnit}
                                    options={units.map((unit) => ({ value: unit.id, label: unit.name, depth: unit.depth }))}
                                />
                            )}
                        </Field>
                        <Button type="submit" block icon={BookMarked} busy={saving}>
                            {t`Зареєструвати`}
                        </Button>
                    </div>
                </Card>
            </form>
        </>
    );
}
