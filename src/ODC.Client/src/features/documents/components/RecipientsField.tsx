import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useState } from "react";
import type { RecipientOptionDto } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Checkbox } from "@/shared/ui/Checkbox";
import { Field } from "@/shared/ui/Field";
import { Icon } from "@/shared/ui/Icon";
import { SearchInput } from "@/shared/ui/SearchInput";
import { acquaintanceRecipientsQuery, minRecipientTerm } from "@/features/documents/api/acquaintanceApi";
import {
    maxRecipientChoices,
    recipientIcons,
    recipientKey,
    recipientKindNames,
    type ChosenRecipient,
} from "@/features/documents/lib/recipients";
import styles from "./RecipientsField.module.css";
import picker from "./RouteField.module.css";

/**
 * Props of {@link RecipientsField}.
 */
export interface RecipientsFieldProps {
    /** The chosen recipients. */
    readonly value: readonly ChosenRecipient[];
    /** Called with another choice. */
    readonly onChange: (value: readonly ChosenRecipient[]) => void;
    /** Whether the choice is being sent. */
    readonly disabled: boolean;
}

/**
 * Chooses who reads a document: units (with those under them or alone), positions, groups and people, found by one search.
 * @param props The props.
 * @returns The search and the chosen recipients.
 */
export function RecipientsField({ value, onChange, disabled }: RecipientsFieldProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const { data } = useQuery(acquaintanceRecipientsQuery(term));
    const taken = new Set(value.map(({ option }) => recipientKey(option)));
    const found = data?.filter((option) => !taken.has(recipientKey(option)));
    const searching = term.length >= minRecipientTerm;
    const full = value.length >= maxRecipientChoices;

    return (
        <div className={layout.stackSm}>
            <Field
                label={t`Кого ознайомити`}
                hint={
                    full
                        ? t`Більше адресатів додати не можна. Оберіть підрозділ замість окремих людей.`
                        : t`Щонайменше два символи назви підрозділу, посади, групи або імені працівника.`
                }
            >
                {(ids) => (
                    <SearchInput id={ids.id} value={term} placeholder={t`Підрозділ, посада, група або людина`} onSearch={setTerm} />
                )}
            </Field>
            {searching && found?.length === 0 && (
                <p className={picker.noResults} role="status">
                    {data?.length ? t`Усе знайдене вже вибрано` : t`Нічого не знайдено`}
                </p>
            )}
            {searching && !full && found && found.length > 0 && (
                <ul className={picker.results} aria-label={t`Знайдені адресати`}>
                    {found.map((option) => (
                        <li key={recipientKey(option)}>
                            <button
                                type="button"
                                disabled={disabled}
                                onClick={() => {
                                    onChange([...value, { option, withSubUnits: option.kind === "Unit" }]);
                                    setTerm("");
                                }}
                            >
                                <Recipient option={option} />
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            {value.length > 0 && (
                <ul className={styles.chosen} aria-label={t`Вибрані адресати`}>
                    {value.map(({ option, withSubUnits }) => {
                        const key = recipientKey(option);
                        const name = option.name;
                        return (
                            <li key={key} className={styles.item}>
                                <Recipient option={option} />
                                {option.kind === "Unit" && (
                                    <Checkbox
                                        checked={withSubUnits}
                                        disabled={disabled}
                                        aria-label={t`Разом із підпорядкованими: ${name}`}
                                        onChange={(event) => {
                                            const checked = event.target.checked;
                                            onChange(
                                                value.map((item) =>
                                                    recipientKey(item.option) === key ? { ...item, withSubUnits: checked } : item,
                                                ),
                                            );
                                        }}
                                    >
                                        {t`Разом із підпорядкованими`}
                                    </Checkbox>
                                )}
                                <Button
                                    variant="ghost"
                                    size="sm"
                                    iconOnly
                                    icon={X}
                                    disabled={disabled}
                                    onClick={() => onChange(value.filter((item) => recipientKey(item.option) !== key))}
                                >
                                    {t`Прибрати: ${name}`}
                                </Button>
                            </li>
                        );
                    })}
                </ul>
            )}
        </div>
    );
}

/**
 * A recipient: its picture, its name, what it is and where.
 * @param props The recipient.
 * @returns The line.
 */
function Recipient({ option }: { readonly option: RecipientOptionDto }) {
    const { t } = useLingui();
    return (
        <span className={styles.option}>
            <Icon icon={recipientIcons[option.kind]} size="sm" />
            <span className={styles.text}>
                <span className={styles.name}>{option.name}</span>
                <span className={styles.detail}>{[t(recipientKindNames[option.kind]), option.detail].filter(Boolean).join(" · ")}</span>
            </span>
        </span>
    );
}
