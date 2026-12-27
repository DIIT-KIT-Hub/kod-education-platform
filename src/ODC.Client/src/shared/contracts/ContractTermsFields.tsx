import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { useState, type ReactNode } from "react";
import { Checkbox } from "@/shared/ui/Checkbox";
import { DatePicker } from "@/shared/ui/DatePicker";
import { Field } from "@/shared/ui/Field";
import { PersonSearch } from "@/shared/ui/PersonSearch";
import { Select } from "@/shared/ui/Select";
import { Textarea } from "@/shared/ui/Textarea";
import { TextInput } from "@/shared/ui/TextInput";
import { contractPeopleQuery, contractUnitsQuery } from "./contractsApi";
import { contractCurrencies, contractLimits, contractProblems, type ContractForm } from "./contractTerms";
import styles from "./Contract.module.css";

/** The choice of a currency that is not on the list. */
const otherCurrency = "other";

/**
 * Props of {@link ContractTermsFields}.
 */
export interface ContractTermsFieldsProps {
    /** The terms as typed. */
    readonly form: ContractForm;
    /** Whether to show what is wrong: the person has tried to save. */
    readonly checked: boolean;
    /** Leaves out who keeps the contract and the notes: a supplementary agreement changes neither. */
    readonly limited?: boolean;
    /** Called with the changed terms. */
    readonly onChange: (form: ContractForm) => void;
    /** What stands right under the controls (the proposals from the file). */
    readonly below?: Partial<Record<"number" | "signedOn" | "amount" | "currency", ReactNode>>;
}

/**
 * The fields of the terms of a contract. Only the subject is required.
 * @param props The props.
 * @returns The fields.
 */
export function ContractTermsFields({ form, checked, limited = false, onChange, below }: ContractTermsFieldsProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const people = useQuery(contractPeopleQuery(term));
    const units = useQuery({ ...contractUnitsQuery, enabled: !limited });
    const [other, setOther] = useState(!contractCurrencies.some((code) => code === form.currency));
    // A currency that came not from the list is shown as its code too.
    const byCode = other || (form.currency !== "" && !contractCurrencies.some((code) => code === form.currency));
    const problems = checked ? contractProblems(form) : {};
    const unit = form.unit;
    const offered = units.data ?? [];
    const unitOptions = [
        { value: "", label: t({ message: "Не вказано", context: "contract-unit" }) },
        // The unit the contract has stays on offer to somebody who may not choose it anew.
        ...(unit && !offered.some((item) => item.id === unit.id) ? [{ value: unit.id, label: unit.name }] : []),
        ...offered.map((item) => ({ value: item.id, label: item.name, depth: item.depth })),
    ];

    /**
     * Changes some of the terms.
     * @param changes The changed terms.
     */
    function change(changes: Partial<ContractForm>): void {
        onChange({ ...form, ...changes });
    }

    return (
        <div className={styles.grid}>
            <Field
                label={t`Предмет договору`}
                required
                className={styles.full}
                error={problems.subject && t(problems.subject)}
                hint={t`Коротко: що постачають, виконують чи орендують.`}
            >
                {(ids) => (
                    <Textarea
                        {...ids}
                        rows={2}
                        maxLength={contractLimits.subject}
                        value={form.subject}
                        onChange={(event) => change({ subject: event.target.value })}
                    />
                )}
            </Field>
            <Field label={t`Номер договору`} hint={t`Номер, про який домовилися сторони.`}>
                {(ids) => (
                    <>
                        <TextInput
                            {...ids}
                            maxLength={contractLimits.number}
                            value={form.number}
                            onChange={(event) => change({ number: event.target.value })}
                        />
                        {below?.number}
                    </>
                )}
            </Field>
            <Field label={t`Дата укладення`}>
                {(ids) => (
                    <>
                        <DatePicker {...ids} value={form.signedOn} onChange={(signedOn) => change({ signedOn })} />
                        {below?.signedOn}
                    </>
                )}
            </Field>
            <Field label={t`Сума`} error={problems.amount && t(problems.amount)} hint={t`Залиште порожнім, якщо договір не має суми.`}>
                {(ids) => (
                    <>
                        <TextInput
                            {...ids}
                            inputMode="decimal"
                            autoComplete="off"
                            maxLength={24}
                            value={form.amount}
                            onChange={(event) => change({ amount: event.target.value })}
                        />
                        {below?.amount}
                    </>
                )}
            </Field>
            <Field label={t`Валюта`} error={problems.currency && t(problems.currency)}>
                {(ids) => (
                    <>
                        <div className={styles.currency}>
                            <Select
                                {...ids}
                                value={byCode ? otherCurrency : form.currency}
                                onChange={(value) => {
                                    setOther(value === otherCurrency);
                                    change({ currency: value === otherCurrency ? "" : value });
                                }}
                                options={[
                                    ...contractCurrencies.map((code) => ({ value: code, label: code })),
                                    { value: otherCurrency, label: t({ message: "Інша", context: "currency" }) },
                                ]}
                            />
                            {byCode && (
                                <TextInput
                                    aria-label={t`Код валюти`}
                                    aria-invalid={problems.currency ? true : undefined}
                                    placeholder="CHF"
                                    autoComplete="off"
                                    maxLength={3}
                                    value={form.currency}
                                    onChange={(event) => {
                                        // Emptied, the field of the code stays where it is.
                                        setOther(true);
                                        change({ currency: event.target.value.toUpperCase() });
                                    }}
                                />
                            )}
                        </div>
                        {below?.currency}
                    </>
                )}
            </Field>
            <Checkbox
                className={styles.full}
                checked={form.includesVat}
                onChange={(event) => change({ includesVat: event.target.checked })}
            >
                {t`Сума з ПДВ`}
            </Checkbox>
            <div className={styles.term}>
                <Field label={t`Діє з`}>
                    {(ids) => <DatePicker {...ids} value={form.startsOn} onChange={(startsOn) => change({ startsOn })} />}
                </Field>
                <Field
                    label={t`Діє до`}
                    required={form.automatic}
                    error={problems.endsOn && t(problems.endsOn)}
                    hint={t`Останній день дії. Залиште порожнім для безстрокового договору.`}
                >
                    {(ids) => <DatePicker {...ids} value={form.endsOn} onChange={(endsOn) => change({ endsOn })} />}
                </Field>
            </div>
            <Checkbox
                className={styles.full}
                checked={form.automatic}
                onChange={(event) => change({ automatic: event.target.checked })}
                hint={t`Кабінет сам перенесе останній день, якщо договір не розірвано.`}
            >
                {t`Продовжується автоматично`}
            </Checkbox>
            {form.automatic && (
                <>
                    <Field label={t`На скільки місяців`} required error={problems.months && t(problems.months)}>
                        {(ids) => (
                            <TextInput
                                {...ids}
                                inputMode="numeric"
                                maxLength={3}
                                value={form.months}
                                onChange={(event) => change({ months: event.target.value })}
                            />
                        )}
                    </Field>
                    <Field
                        label={t`За скільки днів повідомити про непродовження`}
                        required
                        error={problems.noticeDays && t(problems.noticeDays)}
                    >
                        {(ids) => (
                            <TextInput
                                {...ids}
                                inputMode="numeric"
                                maxLength={3}
                                value={form.noticeDays}
                                onChange={(event) => change({ noticeDays: event.target.value })}
                            />
                        )}
                    </Field>
                </>
            )}
            {!limited && (
                <>
                    <PersonSearch
                        label={t`Відповідальна особа`}
                        hint={t`Бачитиме договір, щойно його укладуть, і отримуватиме нагадування про строки.`}
                        term={term}
                        onTerm={setTerm}
                        found={people.data}
                        person={form.responsible}
                        onPerson={(responsible) => change({ responsible })}
                    />
                    <Field label={t`Відповідальний підрозділ`}>
                        {(ids) => (
                            <Select
                                {...ids}
                                value={unit?.id ?? ""}
                                onChange={(id) => {
                                    const chosen = unitOptions.find((option) => option.value === id);
                                    change({ unit: id && chosen ? { id, name: chosen.label } : null });
                                }}
                                options={unitOptions}
                            />
                        )}
                    </Field>
                    <Field
                        label={t`Нотатки`}
                        className={styles.full}
                        hint={t`Їх бачать автор, відповідальна особа й ті, хто керує документом. Учасники маршруту їх не бачать.`}
                    >
                        {(ids) => (
                            <Textarea
                                {...ids}
                                maxLength={contractLimits.notes}
                                value={form.notes}
                                onChange={(event) => change({ notes: event.target.value })}
                            />
                        )}
                    </Field>
                </>
            )}
        </div>
    );
}
