import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CopyCheck } from "lucide-react";
import { useEffect, useState } from "react";
import { Link } from "react-router";
import { formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { incomingDuplicateQuery } from "@/features/documents/api/registrationApi";
import type { FactsDraft } from "@/features/documents/lib/registration";

/** How long after the last change the journals are asked, in milliseconds. */
const pause = 500;

/**
 * Warns that the same document of a correspondent — by their name, number and date — is registered already. The server
 * refuses a second registration too.
 * @param props The facts as they are being written.
 * @returns The warning, or nothing.
 */
export function DuplicateWarning({ facts }: { readonly facts: FactsDraft }) {
    const { t } = useLingui();
    const [settled, setSettled] = useState(facts);
    const { correspondentId, correspondentName, correspondentNumber, correspondentDate } = settled;
    const complete = correspondentName.trim() !== "" && correspondentNumber.trim() !== "" && correspondentDate !== "";
    const duplicate = useQuery(
        incomingDuplicateQuery(
            complete
                ? {
                      correspondentNumber: correspondentNumber.trim(),
                      correspondentDate,
                      correspondentId,
                      correspondentName: correspondentId === null ? correspondentName.trim() : null,
                  }
                : null,
        ),
    ).data;

    useEffect(() => {
        const timer = setTimeout(() => setSettled(facts), pause);
        return () => clearTimeout(timer);
    }, [facts]);

    if (!duplicate) {
        return null;
    }

    const { index, documentId } = duplicate;
    const day = formatDay(duplicate.registeredOn);
    return (
        <Alert tone="danger" icon={CopyCheck} title={t`Такий документ уже зареєстровано`}>
            {t`Документ цього кореспондента з таким номером і датою має індекс ${index} від ${day}.`}{" "}
            {documentId ? (
                <Link className={layout.link} to={`/documents/${documentId}`} target="_blank" rel="noreferrer">
                    {t`Відкрити документ`}
                    <span className={layout.visuallyHidden}> {t`(відкриється в новій вкладці)`}</span>
                </Link>
            ) : (
                t`Відкрити документ може лише той, хто має до нього доступ.`
            )}
        </Alert>
    );
}
