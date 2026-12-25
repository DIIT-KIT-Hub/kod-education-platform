import { useLingui } from "@lingui/react/macro";
import { Alert } from "@/shared/ui/Alert";

/**
 * Props of {@link InternationalKeyAlert}.
 */
export interface InternationalKeyAlertProps {
    /** Whether several documents are signed at once, some of them for other recipients. */
    readonly several?: boolean;
}

/**
 * Says before anything is signed that the key read cannot sign for recipients in the EU, and what to do about it.
 * @param props The props.
 * @returns The alert.
 */
export function InternationalKeyAlert({ several = false }: InternationalKeyAlertProps) {
    const { t } = useLingui();
    return (
        <Alert tone="danger" title={t`Цей ключ не підходить для отримувачів у ЄС`}>
            {several
                ? t`Серед обраних документів є призначені для отримувачів у ЄС. Їх підписують ключем ECDSA або RSA, а в цьому ключі немає такого сертифіката для підпису.`
                : t`Автор призначив документ для отримувачів у ЄС. Його підписують ключем ECDSA або RSA, а в цьому ключі немає такого сертифіката для підпису.`}{" "}
            {t`Нічого не підписано. Попросіть свого надавача електронних довірчих послуг видати ключ ECDSA або RSA, а тоді зчитайте його тут.`}
        </Alert>
    );
}
