import { useLingui } from "@lingui/react/macro";
import type { ReactNode } from "react";
import type { CorrespondenceWay, DocumentFlow } from "@/shared/api/schema";
import { correspondenceWayNames } from "@/shared/i18n/display";
import { kyivDay } from "@/shared/i18n/format";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import {
    correspondenceWays,
    factsProblems,
    maxCorrespondentNumberLength,
    maxSummaryLength,
    type FactsDraft,
} from "@/features/documents/lib/registration";
import { CorrespondentField } from "./CorrespondentField";
import styles from "./Registration.module.css";

/**
 * Props of {@link RegistrationFactsFields}.
 */
export interface RegistrationFactsFieldsProps {
    /** The flow of the document: an internal one has no correspondent. */
    readonly flow: DocumentFlow;
    /** The facts. */
    readonly facts: FactsDraft;
    /** Whether to show what is wrong: once the person tried to save. */
    readonly checked: boolean;
    /** Called with the facts after a change. */
    readonly onChange: (facts: FactsDraft) => void;
    /** What stands right under the controls (the proposals from the file). */
    readonly below?: FactsBelow;
}

/**
 * What stands under the controls of the facts, by the fact.
 */
export interface FactsBelow {
    /** Under the correspondent. */
    readonly correspondent?: ReactNode;
    /** Under their number. */
    readonly number?: ReactNode;
    /** Under their date. */
    readonly date?: ReactNode;
}

/**
 * What a registrar writes of a document besides its index: the correspondent with their number and date, the way, the
 * summary, the sheets and the annexes.
 * @param props The props.
 * @returns The fields.
 */
export function RegistrationFactsFields({ flow, facts, checked, onChange, below }: RegistrationFactsFieldsProps) {
    const { t } = useLingui();
    const problems = checked ? factsProblems(facts, flow) : {};
    const incoming = flow === "Incoming";
    const countFields = [
        { key: "sheetCount", label: t`Аркушів` },
        { key: "annexCount", label: t`Додатків` },
    ] as const;

    return (
        <div className={styles.facts}>
            {flow !== "Internal" && (
                <>
                    <CorrespondentField
                        label={incoming ? t`Кореспондент` : t`Адресат`}
                        required={incoming}
                        value={{ id: facts.correspondentId, name: facts.correspondentName }}
                        error={problems.correspondentName && t(problems.correspondentName)}
                        onChange={({ id, name }) => onChange({ ...facts, correspondentId: id, correspondentName: name })}
                        below={below?.correspondent}
                    />
                    <Field label={t`Номер кореспондента`} hint={incoming ? t`Вихідний номер, який стоїть на документі.` : undefined}>
                        {(ids) => (
                            <>
                                <TextInput
                                    {...ids}
                                    value={facts.correspondentNumber}
                                    maxLength={maxCorrespondentNumberLength}
                                    autoComplete="off"
                                    onChange={(event) => onChange({ ...facts, correspondentNumber: event.target.value })}
                                />
                                {below?.number}
                            </>
                        )}
                    </Field>
                    <Field label={t`Дата кореспондента`}>
                        {(ids) => (
                            <>
                                <DatePicker
                                    {...ids}
                                    value={facts.correspondentDate}
                                    max={kyivDay(new Date())}
                                    onChange={(correspondentDate) => onChange({ ...facts, correspondentDate })}
                                />
                                {below?.date}
                            </>
                        )}
                    </Field>
                    <Field label={incoming ? t`Спосіб надходження` : t`Спосіб надсилання`} className={styles.full}>
                        {(ids) => (
                            <Select
                                {...ids}
                                value={facts.way}
                                onChange={(way) => onChange({ ...facts, way: way as CorrespondenceWay | "" })}
                                options={[
                                    { value: "", label: t`Не вказано` },
                                    ...correspondenceWays.map((way) => ({ value: way, label: t(correspondenceWayNames[way]) })),
                                ]}
                            />
                        )}
                    </Field>
                </>
            )}
            <Field label={t`Короткий зміст`} hint={t`Що запише журнал про документ.`} className={styles.full}>
                {(ids) => (
                    <Textarea
                        {...ids}
                        value={facts.summary}
                        maxLength={maxSummaryLength}
                        rows={3}
                        onChange={(event) => onChange({ ...facts, summary: event.target.value })}
                    />
                )}
            </Field>
            {countFields.map(({ key, label }) => {
                const problem = problems[key];
                return (
                    <Field key={key} label={label} error={problem && t(problem)}>
                        {(ids) => (
                            <TextInput
                                {...ids}
                                className={styles.count}
                                value={facts[key]}
                                inputMode="numeric"
                                maxLength={6}
                                autoComplete="off"
                                onChange={(event) => onChange({ ...facts, [key]: event.target.value })}
                            />
                        )}
                    </Field>
                );
            })}
        </div>
    );
}
