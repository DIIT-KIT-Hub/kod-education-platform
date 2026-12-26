import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { X } from "lucide-react";
import { useState } from "react";
import type { DocumentListItemDto } from "@/shared/api/schema";
import { numberLabel } from "@/shared/i18n/display";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { SearchInput } from "@/shared/ui/SearchInput";
import { documentListQuery } from "@/features/documents/api/documentsApi";
import results from "./CounterpartySearch.module.css";
import styles from "./Registration.module.css";

/** The shortest text the documents are looked for by. */
const minTermLength = 2;

/** How many found documents are offered. */
const offeredCount = 8;

/**
 * Props of {@link AnsweredDocumentField}.
 */
export interface AnsweredDocumentFieldProps {
    /** The outgoing document: it is no answer to itself. */
    readonly documentId: string;
    /** The document chosen, if any. */
    readonly document: DocumentListItemDto | null;
    /** Called with the document, or null to take it off. */
    readonly onChange: (document: DocumentListItemDto | null) => void;
}

/**
 * Chooses the incoming document an outgoing one answers, among those the person sees.
 * @param props The props.
 * @returns The field, or the chosen document.
 */
export function AnsweredDocumentField({ documentId, document, onChange }: AnsweredDocumentFieldProps) {
    const { t } = useLingui();
    const [term, setTerm] = useState("");
    const searching = document === null && term.length >= minTermLength;
    const found = useQuery({
        ...documentListQuery({
            scope: "Accessible",
            search: term,
            exclude: [documentId],
            page: 1,
            pageSize: offeredCount,
            descending: false,
        }),
        enabled: searching,
    });

    if (document) {
        return (
            <div className={styles.chosen}>
                <span>
                    {t`Відповідь на документ:`} {document.title} · {t(numberLabel(document.registrationNumber))}
                </span>
                <Button variant="ghost" size="sm" iconOnly icon={X} onClick={() => onChange(null)}>
                    {t`Прибрати документ`}
                </Button>
            </div>
        );
    }

    const items = searching ? found.data?.items : undefined;
    return (
        <div className={styles.correspondent}>
            <Field label={t`Відповідь на вхідний документ`} hint={t`Необов'язково. Документи буде пов'язано.`}>
                {(ids) => <SearchInput id={ids.id} value={term} placeholder={t`Назва або реєстраційний номер`} onSearch={setTerm} />}
            </Field>
            {items?.length === 0 && (
                <p className={results.nothing} role="status">
                    {t`Документів не знайдено`}
                </p>
            )}
            {items && items.length > 0 && (
                <ul className={results.results} aria-label={t`Знайдені документи`}>
                    {items.map((item) => (
                        <li key={item.id}>
                            <button type="button" onClick={() => onChange(item)}>
                                <span>{item.title}</span>
                                <small>
                                    {t(numberLabel(item.registrationNumber))} · {item.type.name}
                                </small>
                            </button>
                        </li>
                    ))}
                </ul>
            )}
        </div>
    );
}
