import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Download, FileText } from "lucide-react";
import { useState } from "react";
import type { ResolutionDto, ResolutionSignatureDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { resolutionSignatureQuery, resolutionSignatureUrl } from "@/features/documents/api/resolutionsApi";
import statementStyles from "./AcquaintanceSigningDialog.module.css";
import { PagedItems } from "@/shared/ui/PagedItems";
import styles from "./Resolutions.module.css";

/**
 * The signatures of the author under a resolution, the earlier ones too: each opens the statement it stands under.
 * @param props The resolution.
 * @returns The list; nothing for a resolution nobody signed.
 */
export function ResolutionSignatures({ resolution }: { readonly resolution: ResolutionDto }) {
    const { t } = useLingui();
    const [shown, setShown] = useState<ResolutionSignatureDto | null>(null);
    const [open, setOpen] = useState(false);
    if (resolution.signatures.length === 0) {
        return null;
    }

    /**
     * Opens the statement of a signature.
     * @param signature The signature.
     */
    function show(signature: ResolutionSignatureDto): void {
        setShown(signature);
        setOpen(true);
    }

    return (
        <>
            <PagedItems items={resolution.signatures}>
                {(shown) => (
                    <ul className={styles.answers} aria-label={t`Підписи автора доручення`}>
                        {shown.map((signature) => {
                            const moment = formatDateTime(signature.signedAt);
                            return (
                                <li key={signature.id} className={styles.head}>
                                    <span className={layout.muted}>
                                        {signature.isCurrent ? t`Підписано ${moment}` : t`Підписано ${moment}, до пізніших змін`}
                                    </span>
                                    <Button
                                        variant="ghost"
                                        size="sm"
                                        icon={FileText}
                                        aria-label={t`Показати підписану заяву від ${moment}`}
                                        onClick={() => show(signature)}
                                    >
                                        {t`Підписана заява`}
                                    </Button>
                                </li>
                            );
                        })}
                    </ul>
                )}
            </PagedItems>
            {shown && (
                <Dialog
                    wide
                    open={open}
                    onClose={() => setOpen(false)}
                    title={t`Підписана заява`}
                    description={t`Саме цей текст автор доручення підписав своїм ключем.`}
                >
                    <SignedStatement resolutionId={resolution.id} signatureId={shown.id} />
                </Dialog>
            )}
        </>
    );
}

/**
 * Props of {@link SignedStatement}.
 */
interface SignedStatementProps {
    /** The resolution. */
    readonly resolutionId: string;
    /** The signature. */
    readonly signatureId: string;
}

/**
 * The statement a signature stands under, its certificate and the file.
 * @param props The props.
 * @returns The content of the window.
 */
function SignedStatement({ resolutionId, signatureId }: SignedStatementProps) {
    const { t } = useLingui();
    const signature = useQuery(resolutionSignatureQuery(resolutionId, signatureId));
    if (signature.isPending) {
        return <SkeletonList rows={4} />;
    }

    if (signature.isError) {
        return <Alert tone="danger">{t`Не вдалося завантажити підписану заяву. Закрийте вікно й спробуйте ще раз.`}</Alert>;
    }

    const { statement, certificateIssuer, certificateSerialNumber, isCurrent } = signature.data;
    return (
        <div className={layout.stack}>
            {!isCurrent && <Alert>{t`Після цього підпису доручення змінили. Заява показує, яким воно було.`}</Alert>}
            {/* A scrollable region takes the keyboard's focus. */}
            <pre className={statementStyles.statement} role="region" aria-label={t`Текст підписаної заяви`} tabIndex={0}>
                {statement}
            </pre>
            <p className={styles.note}>{t`Сертифікат: ${certificateIssuer}, № ${certificateSerialNumber}`}</p>
            <span>
                <ButtonLink
                    variant="secondary"
                    size="sm"
                    icon={Download}
                    href={resolutionSignatureUrl(resolutionId, signatureId)}
                    download=""
                >
                    {t`Завантажити файл підпису`}
                </ButtonLink>
            </span>
        </div>
    );
}
