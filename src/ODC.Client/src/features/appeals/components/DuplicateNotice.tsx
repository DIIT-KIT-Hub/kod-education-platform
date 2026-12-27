import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router";
import { appealStateNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { appealDuplicatesQuery } from "@/features/appeals/api/appealsApi";
import type { PreviousAppeal } from "./PreviousAppealField";

/**
 * Props of {@link DuplicateNotice}.
 */
export interface DuplicateNoticeProps {
    /** The applicant's name, or an empty text. */
    readonly applicantName: string;
    /** The subject, or an empty text. */
    readonly subject: string;
    /** The appeal already chosen as the previous one. */
    readonly previousId: string | null;
    /** Takes a found appeal as the previous one. */
    readonly onPrevious: (appeal: PreviousAppeal) => void;
}

/**
 * Tells that the same applicant already appealed on the same subject within a year: the new one may be a repeated one.
 * @param props The props.
 * @returns The notice, or nothing.
 */
export function DuplicateNotice({ applicantName, subject, previousId, onPrevious }: DuplicateNoticeProps) {
    const { t } = useLingui();
    const found = useQuery({ ...appealDuplicatesQuery(applicantName, subject), enabled: applicantName !== "" && subject !== "" });
    if (!found.data || found.data.length === 0) {
        return null;
    }

    return (
        <Alert title={t`Схоже на повторне звернення`}>
            <p>{t`Цей заявник уже звертався з таким самим питанням протягом року. Перевірте та, якщо це так, позначте звернення повторним.`}</p>
            <ul>
                {found.data.map((item) => {
                    const day = formatDay(item.registeredOn);
                    const state = t(appealStateNames[item.state]);
                    return (
                        <li key={item.id}>
                            <Link className={layout.link} to={`/appeals/${item.id}`} target="_blank" rel="noreferrer">
                                {item.index}
                            </Link>{" "}
                            {t`від ${day}, статус: ${state}`}{" "}
                            {item.id !== previousId && (
                                <Button variant="ghost" size="sm" onClick={() => onPrevious(item)}>
                                    {t`Вказати як попереднє`}
                                </Button>
                            )}
                        </li>
                    );
                })}
            </ul>
        </Alert>
    );
}
