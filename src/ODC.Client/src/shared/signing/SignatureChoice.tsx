import { useLingui } from "@lingui/react/macro";
import type { ReactNode } from "react";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Field } from "@/shared/ui/Field";
import { Segmented } from "@/shared/ui/Segmented";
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
    signatureKind,
} from "./formats";
import styles from "./Signing.module.css";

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
    /** Whether exactly one file is signed and it is XML: only then is XAdES offered enveloped. */
    readonly xml: boolean;
    /** The chosen level (for ASiC it also decides the signature inside). */
    readonly level: SignLevel;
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
 * Every format, type and level of a qualified signature: the format («Виберіть, в якому форматі підписати документ»),
 * then «Тип підпису» (detached or enveloped for CAdES and XAdES — XAdES enveloped only for one XML file —, the signature
 * inside for ASiC; none for PAdES) and «Формат підпису» (the levels of that kind of signature, highest first).
 * @param props The props.
 * @returns The fields.
 */
export function SignatureChoice({
    offered,
    format,
    packaging,
    xml,
    level,
    onFormatChange,
    onPackagingChange,
    onLevelChange,
    children,
}: SignatureChoiceProps) {
    const { t } = useLingui();
    const kind = signatureKind(format, level);
    const offeredPackagings = packagingsOf(format, xml);
    // XAdES enveloped puts the signature inside the signed XML document, so any other file is signed detached.
    const xmlOnly = format === "XAdES" && !xml;

    return (
        <div className={layout.stack}>
            <Field label={t`Виберіть, в якому форматі підписати документ`}>
                {() => (
                    <Segmented
                        stacked
                        label={t`Виберіть, в якому форматі підписати документ`}
                        value={format}
                        onChange={(value) => {
                            onFormatChange(value);
                            onLevelChange(defaultLevel(value));
                        }}
                        options={formats
                            .filter((info) => offered.includes(info.id))
                            .map((info) => ({
                                value: info.id,
                                label: (
                                    <span className={styles.formatLabel}>
                                        <span>{t(info.label)}</span>
                                        {info.recommended && (
                                            <Badge tone="outline" className={styles.recommended}>
                                                {t`Рекомендовано`}
                                            </Badge>
                                        )}
                                    </span>
                                ),
                            }))}
                    />
                )}
            </Field>
            {children}
            {offeredPackagings.length > 0 && (
                <Field
                    label={t`Тип підпису`}
                    hint={
                        xmlOnly
                            ? t`Для XAdES підпис в одному файлі з даними (enveloped) доступний лише для одного файлу XML: підпис вкладається в сам документ.`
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
            {isContainer(format) && (
                <Field label={t`Тип підпису`}>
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
            <Field label={t`Формат підпису`}>
                {(control) => (
                    <Select
                        {...control}
                        value={level}
                        onChange={(value) => onLevelChange(value as SignLevel)}
                        options={levelsOf(format, level).map((item) => ({ value: item.id, label: t(item.title) }))}
                    />
                )}
            </Field>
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
