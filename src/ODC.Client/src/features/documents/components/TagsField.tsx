import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Plus, X } from "lucide-react";
import { useEffect, useRef, useState } from "react";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { tagSuggestionsQuery } from "@/features/documents/api/documentTypesApi";
import { addTag, maxTagLength, maxTags, normalizeTag, sameTag } from "@/features/documents/lib/tags";
import picker from "./RouteField.module.css";
import styles from "./TagsField.module.css";

/**
 * Props of {@link TagsField}.
 */
export interface TagsFieldProps {
    /** The label. */
    readonly label: string;
    /** A hint under the field. */
    readonly hint: string;
    /** The tags. */
    readonly tags: readonly string[];
    /** Called with the new list. */
    readonly onChange: (tags: readonly string[]) => void;
    /** An extra class. */
    readonly className?: string | undefined;
}

/** How long after the last key the suggestions are asked for, in milliseconds. */
const pause = 250;

/**
 * Enters the tags of a document, or the tags documents are looked for by: Enter or a comma adds what was typed, the tags
 * already used in the documents the person sees are offered by their beginning, and a press on a tag takes it off.
 * @param props The props.
 * @returns The field.
 */
export function TagsField({ label, hint, tags, onChange, className }: TagsFieldProps) {
    const { t } = useLingui();
    const input = useRef<HTMLInputElement>(null);
    const [text, setText] = useState("");
    const [term, setTerm] = useState("");
    const [announced, setAnnounced] = useState("");
    const typed = normalizeTag(text);
    const full = tags.length >= maxTags;
    const found = useQuery({ ...tagSuggestionsQuery(term), enabled: term !== "" && !full });
    const suggestions =
        typed === ""
            ? []
            : (found.data ?? []).filter(
                  (tag) =>
                      tag.toLocaleLowerCase("uk").startsWith(typed.toLocaleLowerCase("uk")) &&
                      !sameTag(tag, typed) &&
                      !tags.some((item) => sameTag(item, tag)),
              );

    useEffect(() => {
        const timer = setTimeout(() => setTerm(typed), pause);
        return () => clearTimeout(timer);
    }, [typed]);

    /**
     * Adds tags; one that is there already is only taken out of the field.
     * @param values What was typed, pasted or chosen.
     * @param rest What stays in the field.
     */
    function add(values: readonly string[], rest = ""): void {
        const next = values.reduce(addTag, tags);
        setText(rest);
        if (next !== tags) {
            const names = next.slice(tags.length).join(", ");
            onChange(next);
            setAnnounced(t`Додано: ${names}`);
        }
    }

    /**
     * Takes a tag off; the field takes the focus of its button, which is gone.
     * @param tag The tag.
     */
    function remove(tag: string): void {
        onChange(tags.filter((item) => item !== tag));
        setAnnounced(t`Прибрано: ${tag}`);
        requestAnimationFrame(() => input.current?.focus());
    }

    return (
        <div
            className={[styles.root, className].filter(Boolean).join(" ")}
            onBlur={(event) => {
                // What was typed and left without Enter is a tag too: the next press may be the one that saves.
                if (typed !== "" && !event.currentTarget.contains(event.relatedTarget)) {
                    add([text]);
                }
            }}
        >
            <Field label={label} hint={full ? t`Додано найбільшу кількість тегів: ${maxTags}.` : hint}>
                {(ids) => (
                    <span className={styles.entry}>
                        <TextInput
                            {...ids}
                            ref={input}
                            value={text}
                            maxLength={maxTagLength}
                            autoComplete="off"
                            readOnly={full}
                            onChange={(event) => {
                                const parts = event.target.value.split(",");
                                const rest = parts.pop() ?? "";
                                if (parts.length > 0) {
                                    add(parts, rest);
                                } else {
                                    setText(rest);
                                }
                            }}
                            onKeyDown={(event) => {
                                if (event.key === "Enter" && !event.nativeEvent.isComposing) {
                                    event.preventDefault();
                                    add([text]);
                                } else if (event.key === "Escape" && text !== "") {
                                    event.stopPropagation();
                                    setText("");
                                }
                            }}
                        />
                        <Button
                            variant="secondary"
                            size="sm"
                            iconOnly
                            icon={Plus}
                            disabled={typed === "" || full}
                            onClick={() => add([text])}
                        >
                            {t`Додати тег`}
                        </Button>
                    </span>
                )}
            </Field>
            {suggestions.length > 0 && (
                <ul className={picker.results} aria-label={t`Теги, які вже є`}>
                    {suggestions.map((tag) => (
                        <li key={tag}>
                            {/* The press keeps the focus in the field: leaving it would add the unfinished text. */}
                            <button
                                type="button"
                                onMouseDown={(event) => event.preventDefault()}
                                onClick={() => {
                                    add([tag]);
                                    input.current?.focus();
                                }}
                            >
                                {tag}
                            </button>
                        </li>
                    ))}
                </ul>
            )}
            {tags.length > 0 && (
                <ul className={styles.chips} aria-label={label}>
                    {tags.map((item) => {
                        const tag = insideQuotes(item);
                        return (
                            <li key={item}>
                                <button
                                    type="button"
                                    className={styles.chip}
                                    aria-label={t`Прибрати тег «${tag}»`}
                                    onClick={() => remove(item)}
                                >
                                    {item}
                                    <X aria-hidden="true" />
                                </button>
                            </li>
                        );
                    })}
                </ul>
            )}
            <span className={layout.visuallyHidden} role="status">
                {announced}
            </span>
        </div>
    );
}
