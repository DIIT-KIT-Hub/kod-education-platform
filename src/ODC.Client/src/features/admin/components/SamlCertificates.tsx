import { useLingui } from "@lingui/react/macro";
import type { SamlCertificateDto } from "@/shared/api/schema";
import { formatDate } from "@/shared/i18n/format";
import { Badge } from "@/shared/ui/Badge";
import { endsSoon, isExpired } from "@/features/admin/lib/samlProvider";
import styles from "./SamlCertificates.module.css";

/**
 * The signing certificates of a SAML provider: whom each was issued to, its thumbprint to compare with the provider's page and
 * until when it counts.
 * @param props The certificates.
 * @returns The list.
 */
export function SamlCertificates({ certificates }: { readonly certificates: readonly SamlCertificateDto[] }) {
    const { t } = useLingui();
    return (
        <ul className={styles.certificates}>
            {certificates.map((certificate) => {
                const until = formatDate(certificate.notAfter);
                return (
                    <li key={certificate.thumbprint}>
                        <div className={styles.subject}>{certificate.subject}</div>
                        <div className={styles.thumbprint}>{certificate.thumbprint}</div>
                        {isExpired(certificate) ? (
                            <Badge tone="danger">{t`Строк дії минув ${until}`}</Badge>
                        ) : endsSoon(certificate) ? (
                            <Badge tone="warning">{t`Діє до ${until}: додайте наступний сертифікат провайдера`}</Badge>
                        ) : (
                            t`Діє до ${until}`
                        )}
                    </li>
                );
            })}
        </ul>
    );
}
