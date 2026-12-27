import { useLingui } from "@lingui/react/macro";
import { Pencil, Plus, RotateCcw, Trash2 } from "lucide-react";
import { useRef, useState } from "react";
import type { TypeSignDto, TypeSignPlace } from "@/shared/api/schema";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import { TextInput } from "@/shared/ui/TextInput";
import {
    maxSignLength,
    maxSigns,
    newSign,
    signDraftsOf,
    signPlaceNames,
    signProblem,
    signWeights,
    type SignDraft,
} from "@/features/documents/lib/typeSigns";
import styles from "./TypeSigns.module.css";

/**
 * Props of {@link TypeSigns}.
 */
export interface TypeSignsProps {
    /** The organization's own signs, or null while the built-in ones are in force. */
    readonly signs: readonly SignDraft[] | null;
    /** The built-in signs of the type; empty for a type the organization made. */
    readonly defaults: readonly TypeSignDto[];
    /** Whether to show what is wrong: once the person tried to save. */
    readonly checked: boolean;
    /** Called with the signs after a change; null for the built-in ones. */
    readonly onChange: (signs: readonly SignDraft[] | null) => void;
}

/** The places in the order of the list. */
const places = Object.keys(signPlaceNames) as TypeSignPlace[];

/**
 * The words by which the cabinet proposes a type for a file: the built-in ones to read, or the organization's own to change.
 * @param props The props.
 * @returns The signs.
 */
export function TypeSigns({ signs, defaults, checked, onChange }: TypeSignsProps) {
    const { t } = useLingui();
    const root = useRef<HTMLDivElement>(null);
    const [announced, setAnnounced] = useState("");

    /**
     * Gives the focus to an element once the list is drawn again.
     * @param selector Where to look.
     */
    function focusNext(selector: string): void {
        requestAnimationFrame(() => root.current?.querySelector<HTMLElement>(selector)?.focus());
    }

    /**
     * Names a weight.
     * @param weight The weight.
     * @returns The words.
     */
    function weightName(weight: number): string {
        const known = signWeights.find((item) => item.weight === weight);
        return known ? t(known.name) : String(weight);
    }

    if (signs === null) {
        return (
            <div ref={root} className={layout.stack}>
                {defaults.length === 0 ? (
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {t`Ознак немає, тому кабінет не пропонуватиме цей вид за текстом файлу.`}
                    </p>
                ) : (
                    <>
                        <p className={[layout.textSm, layout.muted].join(" ")}>{t`Діють вбудовані ознаки.`}</p>
                        <ul className={styles.builtIn} aria-label={t`Вбудовані ознаки`}>
                            {defaults.map((sign) => (
                                <li key={sign.text}>
                                    <span className={styles.words}>«{sign.text}»</span>
                                    <span className={styles.meta}>
                                        {[t(signPlaceNames[sign.place]), weightName(sign.weight)].join(" · ")}
                                    </span>
                                </li>
                            ))}
                        </ul>
                    </>
                )}
                <div>
                    <Button
                        variant="secondary"
                        icon={defaults.length === 0 ? Plus : Pencil}
                        onClick={() => {
                            onChange(defaults.length === 0 ? [newSign()] : signDraftsOf(defaults));
                            focusNext("input");
                        }}
                    >
                        {defaults.length === 0 ? t`Додати ознаку` : t`Змінити ознаки`}
                    </Button>
                </div>
            </div>
        );
    }

    const own = signs;

    /**
     * Changes a part of a sign.
     * @param id The sign.
     * @param part The new values.
     */
    function change(id: string, part: Partial<TypeSignDto>): void {
        onChange(own.map((sign) => (sign.id === id ? { ...sign, ...part } : sign)));
    }

    return (
        <div ref={root} className={layout.stack}>
            {own.length === 0 && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Ознак немає, тому кабінет не пропонуватиме цей вид за текстом файлу.`}
                </p>
            )}
            <ol className={styles.signs}>
                {own.map((sign, index) => {
                    const problem = checked ? signProblem(sign, own) : null;
                    const number = index + 1;
                    const name = sign.text.trim() || t`Ознака ${number}`;
                    return (
                        <li key={sign.id} className={styles.sign} data-sign={sign.id}>
                            <Field className={styles.whole} label={t`Слова в документі`} required error={problem ? t(problem) : undefined}>
                                {(ids) => (
                                    <TextInput
                                        {...ids}
                                        value={sign.text}
                                        maxLength={maxSignLength}
                                        autoComplete="off"
                                        onChange={(event) => change(sign.id, { text: event.target.value })}
                                    />
                                )}
                            </Field>
                            <Field label={t`Де шукати`}>
                                {(ids) => (
                                    <Select
                                        {...ids}
                                        value={sign.place}
                                        onChange={(place) => change(sign.id, { place: place as TypeSignPlace })}
                                        options={places.map((place) => ({ value: place, label: t(signPlaceNames[place]) }))}
                                    />
                                )}
                            </Field>
                            <Field label={t`Про що свідчить`}>
                                {(ids) => (
                                    <Select
                                        {...ids}
                                        value={String(sign.weight)}
                                        onChange={(weight) => change(sign.id, { weight: Number(weight) })}
                                        options={signWeights.map((item) => ({ value: String(item.weight), label: t(item.name) }))}
                                    />
                                )}
                            </Field>
                            <Button
                                variant="ghost"
                                size="sm"
                                iconOnly
                                icon={Trash2}
                                className={styles.remove}
                                onClick={() => {
                                    onChange(own.filter((item) => item.id !== sign.id));
                                    setAnnounced(t`Прибрано: ${name}`);
                                    focusNext("[data-add]");
                                }}
                            >
                                {t`Прибрати ознаку: ${name}`}
                            </Button>
                        </li>
                    );
                })}
            </ol>
            <div className={layout.cluster}>
                <Button
                    variant="secondary"
                    icon={Plus}
                    data-add
                    disabled={own.length >= maxSigns}
                    onClick={() => {
                        const sign = newSign();
                        onChange([...own, sign]);
                        focusNext(`[data-sign="${sign.id}"] input`);
                    }}
                >
                    {t`Додати ознаку`}
                </Button>
                {defaults.length > 0 && (
                    <Button
                        variant="ghost"
                        icon={RotateCcw}
                        onClick={() => {
                            onChange(null);
                            focusNext("button");
                        }}
                    >
                        {t`Повернути вбудовані`}
                    </Button>
                )}
            </div>
            {own.length >= maxSigns && (
                <p className={[layout.textSm, layout.muted].join(" ")}>{t`Додано найбільшу кількість ознак: ${maxSigns}.`}</p>
            )}
            <span className={layout.visuallyHidden} role="status">
                {announced}
            </span>
        </div>
    );
}
