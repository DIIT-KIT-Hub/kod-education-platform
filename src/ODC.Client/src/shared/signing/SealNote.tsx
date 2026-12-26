import { useLingui } from "@lingui/react/macro";
import { Award } from "lucide-react";
import type { SealingOrganizationDto } from "@/shared/api/schema";
import { Alert } from "@/shared/ui/Alert";
import type { KeyOwner } from "./client";

/**
 * Props of {@link SealNote}.
 */
export interface SealNoteProps {
    /** Whose seal the document asks for; left out until the server tells it. */
    readonly organization?: SealingOrganizationDto | null | undefined;
    /** The owner of the key that was read, when there is one. */
    readonly owner?: KeyOwner | null;
}

/**
 * Says whose seal is put on a document, and that a personal key does not fit. When the certificate read names another
 * organization it says so before anything is made; the server decides by the certificate itself.
 * @param props The props.
 * @returns The note.
 */
export function SealNote({ organization, owner }: SealNoteProps) {
    const { t } = useLingui();
    const name = organization?.name ?? "";
    const code = organization?.code ?? "";
    const keyCode = owner?.edrpou ?? "";
    const other = code !== "" && keyCode !== "" && !keyCode.includes(code);
    return (
        <>
            <Alert tone="outline" icon={Award} title={organization ? t`Печатка організації «${name}»` : t`Печатка організації`}>
                {organization
                    ? t`Потрібен ключ електронної печатки з кодом ЄДРПОУ ${code}. Ваш особистий ключ не підійде.`
                    : t`Потрібен ключ електронної печатки організації, якій належить документ. Ваш особистий ключ не підійде.`}{" "}
                {t`У документі та в журналі буде записано, що печатку наклали Ви.`}
            </Alert>
            {other && (
                <Alert tone="danger" title={t`Ключ належить іншій організації`}>
                    {t`У сертифікаті цього ключа вказано код ЄДРПОУ ${keyCode}, а документ належить організації з кодом ${code}. Сервер не прийме такої печатки: зчитайте ключ печатки організації, якій належить документ.`}
                </Alert>
            )}
        </>
    );
}
