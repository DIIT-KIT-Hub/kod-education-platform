import { useLingui } from "@lingui/react/macro";
import { SlidersHorizontal } from "lucide-react";
import type { ReactNode } from "react";
import layout from "@/shared/styles/layout.module.css";
import { Disclosure } from "@/shared/ui/Disclosure";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";
import type { SignAlgorithm, SignFormat, SignLevel, SignPackaging } from "./client";
import {
    algorithms,
    containerKinds,
    defaultLevel,
    defaultLevelOf,
    formats,
    isContainer,
    levelsOf,
    packagingsOf,
    recommendedFormat,
    signatureKind,
} from "./formats";

/**
 * Props of {@link SignatureChoice}.
 */
export interface SignatureChoiceProps {
    /** The formats offered, in the order of the choice. */
    readonly offered: readonly SignFormat[];
    /** The chosen format. */
    readonly format: SignFormat;
    /** The chosen packaging (CAdES, XAdES). */
    readonly packaging: SignPackaging;
    /**
     * Why the chosen packaging cannot sign the files (XAdES enveloped of anything but one XML file: {@link
     * packagingProblem}), shown under «Розміщення підпису»; the step or the route cannot go on while it stands.
     */
    readonly packagingError?: string | null;
    /** The chosen level (for ASiC it also decides the signature inside). */
    readonly level: SignLevel;
    /**
     * Whether the document goes to recipients in the EU: only the levels they can validate are offered, and a container holds
     * XAdES without a choice.
     */
    readonly international?: boolean;
    /** Whether the recommended format is marked and advised (signing files); a route has its own advice. */
    readonly recommend?: boolean;
    /**
     * What is chosen now besides the format («XAdES-B-LT · ДСТУ 4145 з ДСТУ 7564»). When given, the settings under the
     * format are folded with it as the hint: the defaults suit most files. Without it every field is shown.
     */
    readonly summary?: string;
    /** Called with another format (the level is set to the format's default as well). */
    readonly onFormatChange: (format: SignFormat) => void;
    /** Called with another packaging. */
    readonly onPackagingChange: (packaging: SignPackaging) => void;
    /** Called with another level. */
    readonly onLevelChange: (level: SignLevel) => void;
    /** Shown between the format and the type of signature: the algorithm, when it is chosen here. */
    readonly children?: ReactNode;
}

/**
 * Every format, type and level of a qualified signature, as Дія offers them: the format as a list («Виберіть, в якому
 * форматі підписати документ», ASiC-E marked recommended with Дія's advice under it), then «Розміщення підпису» (detached or
 * enveloped for CAdES and XAdES — XAdES enveloped puts the signature inside the signed XML document, so another file
 * shows {@link SignatureChoiceProps.packagingError} instead of signing detached —, the signature inside for ASiC; none
 * for PAdES) and «Рівень підпису» (the levels of that kind of signature, highest first). With a
 * {@link SignatureChoiceProps.summary} the settings after the format are folded as «Додаткові параметри», which unfold by
 * themselves when the type cannot sign the files.
 * @param props The props.
 * @returns The fields.
 */
export function SignatureChoice({
    offered,
    format,
    packaging,
    packagingError,
    level,
    international = false,
    recommend = true,
    summary,
    onFormatChange,
    onPackagingChange,
    onLevelChange,
    children,
}: SignatureChoiceProps) {
    const { t } = useLingui();
    const kind = signatureKind(format, level);
    const offeredPackagings = packagingsOf(format);
    const settings = (
        <>
            {children}
            {offeredPackagings.length > 0 && (
                <Field
                    label={t`Розміщення підпису`}
                    error={packagingError ?? undefined}
                    hint={
                        format === "XAdES" && !packagingError
                            ? t`Підпис в одному файлі з даними (enveloped) вкладається в сам документ XML, тож так підписується один файл XML.`
                            : undefined
                    }
                >
                    {(control) => (
                        <Select
                            {...control}
                            value={packaging}
                            onChange={(value) => onPackagingChange(value as SignPackaging)}
                            options={offeredPackagings.map((item) => ({ value: item.id, label: t(item.title) }))}
                        />
                    )}
                </Field>
            )}
            {isContainer(format) && !international && (
                <Field label={t`Формат підпису в контейнері`}>
                    {(control) => (
                        <Select
                            {...control}
                            value={kind}
                            onChange={(value) => onLevelChange(defaultLevelOf(value as "CAdES" | "XAdES"))}
                            options={containerKinds.map((item) => ({ value: item, label: item }))}
                        />
                    )}
                </Field>
            )}
            <Field label={t`Рівень підпису`}>
                {(control) => (
                    <Select
                        {...control}
                        value={level}
                        onChange={(value) => onLevelChange(value as SignLevel)}
                        options={levelsOf(format, level, international).map((item) => ({ value: item.id, label: t(item.title) }))}
                    />
                )}
            </Field>
        </>
    );

    return (
        <div className={layout.stack}>
            <Field
                label={t`Оберіть, у якому форматі підписати документ`}
                hint={
                    recommend && offered.includes(recommendedFormat)
                        ? t`Рекомендуємо підписувати документи у форматі ASiC-E. Це уніфікований формат, що підтримується в більшості країн Європи та дозволяє підписувати кілька файлів одночасно.`
                        : undefined
                }
            >
                {(control) => (
                    <Select
                        {...control}
                        value={format}
                        onChange={(value) => {
                            const next = value as SignFormat;
                            onFormatChange(next);
                            onLevelChange(defaultLevel(next));
                        }}
                        options={formats
                            .filter((info) => offered.includes(info.id))
                            .map((info) => ({
                                value: info.id,
                                label: recommend && info.recommended ? t`${t(info.label)} (рекомендовано)` : t(info.label),
                            }))}
                    />
                )}
            </Field>
            {summary === undefined ? (
                settings
            ) : (
                <Disclosure icon={SlidersHorizontal} title={t`Додаткові параметри`} hint={summary} open={Boolean(packagingError)}>
                    {settings}
                </Disclosure>
            )}
        </div>
    );
}

/**
 * Props of {@link AlgorithmField}.
 */
export interface AlgorithmFieldProps {
    /** The chosen algorithm. */
    readonly value: SignAlgorithm;
    /** Called with another algorithm. */
    readonly onChange: (value: SignAlgorithm) => void;
}

/**
 * «Алгоритм підпису»: the hash a DSTU 4145 key signs with. It is the signer's choice when signing and never part
 * of a route; ECDSA and RSA keys sign with their own algorithm.
 * @param props The props.
 * @returns The field.
 */
export function AlgorithmField({ value, onChange }: AlgorithmFieldProps) {
    const { t } = useLingui();

    return (
        <Field label={t`Алгоритм підпису`} hint={t`Стосується ключів ДСТУ 4145; ключі ECDSA та RSA підписують своїм алгоритмом.`}>
            {(control) => (
                <Select
                    {...control}
                    value={value}
                    onChange={(next) => onChange(next as SignAlgorithm)}
                    options={algorithms.map((item) => ({ value: item.id, label: t(item.title) }))}
                />
            )}
        </Field>
    );
}
