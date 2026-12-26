import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { FileInput, FileSearch, Files, RotateCw } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ImportReportDto } from "@/shared/api/schema";
import { useUnsavedChanges } from "@/shared/lib/unsavedChanges";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Field } from "@/shared/ui/Field";
import { FileDrop } from "@/shared/ui/FileDrop";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { toast } from "@/shared/ui/Toast";
import { documentImportApi } from "@/features/documents/api/documentImportApi";
import { authorUnitsQuery, refreshDocuments } from "@/features/documents/api/documentsApi";
import { documentTypesQuery } from "@/features/documents/api/documentTypesApi";
import { ImportItemCard } from "@/features/documents/components/ImportItemCard";
import styles from "@/features/documents/components/ImportItemCard.module.css";
import { fieldsAreRight } from "@/features/documents/lib/documentFields";
import {
    addFiles,
    filesOf,
    importFieldsOf,
    keepFieldValues,
    maxImportBytes,
    maxImportFiles,
    pairByHand,
    type ImportItem,
} from "@/features/documents/lib/importFiles";

/**
 * Brings in documents signed outside the cabinet: the person adds the files, the server checks them without storing
 * anything, and what it accepts becomes documents once the person has seen the verdicts.
 * @returns The page.
 */
export function ImportDocumentsPage() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const user = useCurrentUser();
    const units = useQuery(authorUnitsQuery).data ?? [];
    const types = useQuery(documentTypesQuery).data ?? [];
    const [items, setItems] = useState<readonly ImportItem[]>([]);
    const [chosenUnit, setUnit] = useState("");
    const [typeId, setType] = useState("");
    // The report answers the documents in their order; any change of the files makes it void.
    const [report, setReport] = useState<ImportReportDto | null>(null);
    const [running, setRunning] = useState<"check" | "create" | null>(null);
    const summary = useRef<HTMLDivElement>(null);
    const unitId = chosenUnit || (units.length === 1 ? (units[0]?.id ?? "") : "");
    const done = report?.isCommitted === true;
    const locked = running !== null || done;
    const accepted = report?.accepted ?? 0;
    const refused = report?.refused ?? 0;
    // The accepted files, and the names of those whose own fields the server would refuse: a check asks for none of them.
    const fitting = items.filter((_, index) => report?.files[index] !== undefined && !report.files[index].errorCode);
    const incomplete = done
        ? ""
        : fitting
              .filter((item) => !fieldsAreRight(importFieldsOf(item.typeId, typeId, types), item.fields))
              .map((item) => item.signed.name)
              .join(", ");
    // The server lets whoever holds one of these search the directory; the import itself needs none of them.
    const findsCounterparties = [Permissions.documentsCreate, Permissions.documentsRegister, Permissions.counterpartiesManage].some(
        (permission) => hasPermission(user, permission),
    );

    // The files and what was typed about them live only on this page until they are imported.
    useUnsavedChanges(() => items.length > 0 && !done);

    // The verdicts are what the person has to read next.
    useEffect(() => {
        if (report) {
            summary.current?.focus();
        }
    }, [report]);

    /**
     * Shows other files: what the server said of the former ones no longer holds.
     * @param next The documents.
     */
    function replace(next: readonly ImportItem[]): void {
        setItems(next);
        setReport(null);
    }

    /**
     * Chooses the type of the documents that name none of their own: those keep only the values the new type has a field for.
     * @param next The type, or an empty string.
     */
    function changeType(next: string): void {
        const before = importFieldsOf("", typeId, types);
        const after = importFieldsOf("", next, types);
        setType(next);
        setItems(items.map((item) => (item.typeId ? item : { ...item, fields: keepFieldValues(before, after, item.fields) })));
    }

    /**
     * Adds the chosen files unless they are too many or too large together.
     * @param files The files.
     */
    function add(files: readonly File[]): void {
        const all = [...filesOf(items), ...files];
        if (all.length > maxImportFiles) {
            toast(t`За один раз можна додати не більше ${maxImportFiles} файлів, разом з оригіналами.`, { tone: "warning" });
        } else if (all.reduce((sum, file) => sum + file.size, 0) > maxImportBytes) {
            toast(t`Файли разом завеликі. Імпортуйте їх частинами.`, { tone: "warning" });
        } else if (files.length > 0) {
            replace(addFiles(items, files));
        }
    }

    /**
     * Has the server check the files; nothing is stored.
     */
    async function check(): Promise<void> {
        setRunning("check");
        try {
            setReport(await documentImportApi.check(items, { unitId, typeId, types }));
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося перевірити файли. Спробуйте ще раз.`), { tone: "error" });
        }

        setRunning(null);
    }

    /**
     * Creates the documents of the accepted files. The refused ones are not sent again.
     */
    async function create(): Promise<void> {
        setRunning("create");
        try {
            const result = await documentImportApi.create(fitting, { unitId, typeId, types });
            setItems(fitting);
            setReport(result);
            await refreshDocuments(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося імпортувати документи. Спробуйте ще раз.`), { tone: "error" });
        }

        setRunning(null);
    }

    return (
        <>
            <PageHeader
                width="form"
                title={t`Імпорт підписаних документів`}
                subtitle={t`Перенесіть до кабінету документи, які вже підписали в інших сервісах.`}
                breadcrumbs={[{ text: t`Документи`, to: "/documents" }, { text: t`Імпорт` }]}
            />
            <div className={layout.stackLg}>
                <Card
                    title={t`Файли`}
                    subtitle={t`Підписані PDF, контейнери ASiC і файли .p7s. Якщо підпис зберігали окремо, додайте і його, і сам документ.`}
                >
                    <div className={layout.stack}>
                        {!done && (
                            <FileDrop
                                icon={Files}
                                multiple
                                compact={items.length > 0}
                                disabled={locked}
                                title={t`Виберіть файли або перетягніть їх сюди`}
                                hint={t`До ${maxImportFiles} файлів за один раз`}
                                onFiles={add}
                            />
                        )}
                        <div className={styles.fields}>
                            <Field label={t`Підрозділ`} required>
                                {(ids) => (
                                    <Select
                                        {...ids}
                                        disabled={locked}
                                        value={unitId}
                                        placeholder={t`Оберіть підрозділ`}
                                        onChange={setUnit}
                                        options={units.map((unit) => ({ value: unit.id, label: unit.name }))}
                                    />
                                )}
                            </Field>
                            <Field label={t`Вид для всіх документів`}>
                                {(ids) => (
                                    <Select
                                        {...ids}
                                        disabled={locked}
                                        value={typeId}
                                        onChange={changeType}
                                        options={[
                                            { value: "", label: t`Не вказано` },
                                            ...types.filter((type) => type.isActive).map((type) => ({ value: type.id, label: type.name })),
                                        ]}
                                    />
                                )}
                            </Field>
                        </div>
                    </div>
                </Card>

                {report && (
                    <div ref={summary} tabIndex={-1}>
                        <Alert
                            tone={accepted > 0 ? "inverse" : "danger"}
                            icon={FileInput}
                            title={done ? t`Імпортовано документів: ${accepted}` : t`Можна імпортувати: ${accepted}`}
                        >
                            {refused > 0 && <p>{t`Відхилено файлів: ${refused}`}</p>}
                            {!done && accepted > 0 && (
                                <p>{t`Поки що нічого не збережено. Перегляньте результати перевірки підписів, уточніть назви й натисніть «Імпортувати».`}</p>
                            )}
                        </Alert>
                    </div>
                )}

                {items.length > 0 && (
                    <ul className={styles.items} aria-label={t`Документи для імпорту`}>
                        {items.map((item, index) => (
                            <li key={item.key}>
                                <ImportItemCard
                                    item={item}
                                    originals={items
                                        .filter((other) => other.key !== item.key && other.original === null)
                                        .map((other) => ({ key: other.key, name: other.signed.name }))}
                                    types={types}
                                    commonTypeId={typeId}
                                    findsCounterparties={findsCounterparties}
                                    line={report?.files[index]}
                                    locked={locked}
                                    onChange={(changes) =>
                                        setItems(items.map((other) => (other.key === item.key ? { ...other, ...changes } : other)))
                                    }
                                    onPair={(originalKey) => replace(pairByHand(items, item.key, originalKey))}
                                    onRemove={() => replace(items.filter((other) => other.key !== item.key))}
                                />
                            </li>
                        ))}
                    </ul>
                )}

                {incomplete && <Alert>{t`Перед імпортом виправте поля, позначені помилкою. Файли: ${incomplete}`}</Alert>}

                <div className={styles.bar}>
                    {!report && (
                        <Button
                            icon={FileSearch}
                            busy={running === "check"}
                            disabled={items.length === 0 || unitId === "" || locked}
                            onClick={() => void check()}
                        >
                            {t`Перевірити файли`}
                        </Button>
                    )}
                    {report && !done && accepted > 0 && (
                        <Button
                            icon={FileInput}
                            busy={running === "create"}
                            disabled={locked || incomplete !== ""}
                            onClick={() => void create()}
                        >
                            {t`Імпортувати (${accepted})`}
                        </Button>
                    )}
                    {report && !done && (
                        <Button
                            variant="secondary"
                            icon={RotateCw}
                            busy={running === "check"}
                            disabled={locked}
                            onClick={() => void check()}
                        >
                            {t`Перевірити ще раз`}
                        </Button>
                    )}
                    {done && (
                        <>
                            <ButtonLink to="/documents?scope=Accessible&origin=Imported">{t`До імпортованих документів`}</ButtonLink>
                            <Button variant="secondary" icon={Files} onClick={() => replace([])}>
                                {t`Імпортувати інші файли`}
                            </Button>
                        </>
                    )}
                </div>
            </div>
        </>
    );
}
