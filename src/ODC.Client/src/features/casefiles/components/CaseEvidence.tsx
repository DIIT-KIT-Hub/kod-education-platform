import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ShieldCheck } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { CaseEvidenceCheckDto, CaseEvidenceDto } from "@/shared/api/schema";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { toast } from "@/shared/ui/Toast";
import { caseEvidenceQuery, verifyCaseEvidence } from "@/features/casefiles/api/caseEvidenceApi";
import {
    evidenceDigestNames,
    evidenceFailureTexts,
    evidenceProblemTexts,
    evidenceStateNames,
    evidenceStateTones,
} from "@/features/casefiles/lib/caseEvidence";

/**
 * Props of {@link CaseEvidence}.
 */
export interface CaseEvidenceProps {
    /** The closed case. */
    readonly id: string;
}

/**
 * The evidence that the files of a closed case existed unchanged at the times of its time-stamps, and a button that verifies
 * it. Nothing is shown before the answer, since a cabinet that stamps no cases has no such card.
 * @param props The props.
 * @returns The card, or nothing.
 */
export function CaseEvidence({ id }: CaseEvidenceProps) {
    const { t } = useLingui();
    const evidence = useQuery(caseEvidenceQuery(id));
    const [checking, setChecking] = useState(false);
    const [check, setCheck] = useState<CaseEvidenceCheckDto | null>(null);
    if (!evidence.data || (evidence.data.state === "None" && !evidence.data.isEnabled)) {
        return null;
    }

    const { state, isEnabled, firstStampedAt } = evidence.data;

    /**
     * Verifies the record against the stored files.
     */
    async function verify(): Promise<void> {
        setChecking(true);
        setCheck(null);
        try {
            setCheck(await verifyCaseEvidence(id));
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося перевірити свідчення. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setChecking(false);
        }
    }

    return (
        <Card
            title={t`Свідчення збереження`}
            actions={
                firstStampedAt && (
                    <Button variant="secondary" size="sm" icon={ShieldCheck} busy={checking} onClick={() => void verify()}>
                        {t`Перевірити свідчення`}
                    </Button>
                )
            }
        >
            <div className={layout.stack}>
                <div className={layout.cluster}>
                    <Badge tone={evidenceStateTones[state]}>{t(evidenceStateNames[state])}</Badge>
                    {!isEnabled && <Badge tone="warning">{t`Поновлення вимкнено`}</Badge>}
                </div>
                <p className={layout.muted}>
                    {firstStampedAt
                        ? t`Доводить, що файли справи існували й не змінилися від часу першої позначки. Строк дії підписів воно не продовжує і недійсний підпис дійсним не робить.`
                        : t`Кабінет отримає позначку часу для файлів справи сам. Вам нічого робити не потрібно.`}
                </p>
                <EvidenceFacts evidence={evidence.data} />
                {check && <CheckResult check={check} />}
            </div>
        </Card>
    );
}

/**
 * What is known of the evidence.
 * @param props The evidence.
 * @returns The list.
 */
function EvidenceFacts({ evidence }: { readonly evidence: CaseEvidenceDto }) {
    const { t } = useLingui();
    const { firstStampedAt, lastStampedAt, authorityValidUntil, renewAt, failure, nextAttemptAt, digest } = evidence;
    return (
        <DescriptionList
            items={[
                [t`Перша позначка часу`, firstStampedAt && formatDateTime(firstStampedAt)],
                [t`Остання позначка часу`, evidence.renewalCount > 0 && lastStampedAt ? formatDateTime(lastStampedAt) : null],
                [t`Служба позначок часу`, evidence.authority],
                [t`Сертифікат служби чинний до`, authorityValidUntil && formatDay(authorityValidUntil)],
                [t`Поновлень`, firstStampedAt && String(evidence.renewalCount)],
                [t`Наступне поновлення`, renewAt && formatDay(renewAt)],
                [t`Файлів охоплено`, firstStampedAt && String(evidence.fileCount)],
                [t`Алгоритм гешування`, digest && evidenceDigestNames[digest]],
                [t`Остання спроба не вдалася`, failure && t(evidenceFailureTexts[failure])],
                [t`Наступна спроба`, failure && nextAttemptAt && formatDateTime(nextAttemptAt)],
            ]}
        />
    );
}

/**
 * The outcome of a verification.
 * @param props The outcome.
 * @returns The message.
 */
function CheckResult({ check }: { readonly check: CaseEvidenceCheckDto }) {
    const { t } = useLingui();
    const { problem, documentNumber } = check;
    const files = check.fileCount;
    const stamps = check.stamps.length;
    if (problem === null) {
        return (
            <Alert tone="outline" icon={ShieldCheck} title={t`Свідчення дійсне`}>
                {t`Файли справи не змінилися від часу першої позначки. Перевірено файлів: ${files}, позначок часу: ${stamps}.`}
            </Alert>
        );
    }

    const isUnknown = problem === "StatusUnknown";
    return (
        <Alert tone={isUnknown ? "neutral" : "danger"} title={isUnknown ? t`Перевірку не завершено` : t`Свідчення не підтверджено`}>
            <p>{t(evidenceProblemTexts[problem])}</p>
            {documentNumber && <p>{t`Документ ${documentNumber}`}</p>}
        </Alert>
    );
}
