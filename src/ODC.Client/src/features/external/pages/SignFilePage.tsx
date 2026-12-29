import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Link, Navigate } from "react-router";
import { signingPageInfoQuery } from "@/shared/api/signingPageInfo";
import { usePageHold } from "@/shared/session/identity";
import { hasPermission, Permissions, useAuthContext } from "@/shared/session/session";
import { SigningWizard } from "@/shared/signing/SigningWizard";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Card } from "@/shared/ui/Card";
import { PublicHeading, PublicPage } from "@/features/external/components/PublicPage";
import styles from "@/features/external/components/PublicPage.module.css";

/**
 * Anybody signs a file of their own here with their own key, without an account. Everything happens in the browser: the
 * server sees neither the file nor the key, and keeps nothing. Whoever works in the cabinet is led to its own tool, which
 * can also keep a copy.
 * @returns The page.
 */
export function SignFilePage() {
    const { t } = useLingui();
    const { user } = useAuthContext();
    const info = useQuery(signingPageInfoQuery);
    // A visitor's page shows nothing of the cabinet, and a sign-in in another tab must not take their file away (review
    // R6-E01). Whoever is signed in works through their own account here, so their page follows the identity like any other.
    usePageHold(user === null);
    if (user && hasPermission(user, Permissions.signingUse)) {
        return <Navigate to="/signing" replace />;
    }

    const off = info.data?.publicSigning === false;
    return (
        <PublicPage home>
            <PublicHeading title={t`Підписання файлу без входу`}>
                {!off &&
                    t`Підпишіть свій файл власним електронним ключем. Обліковий запис не потрібен, а файл, ключ і пароль не залишають Ваш браузер.`}
            </PublicHeading>
            {off ? (
                <Alert tone="outline" title={t`Підписання без входу вимкнено`}>
                    {t`Підписати файл можна після входу в кабінет.`}
                </Alert>
            ) : (
                <>
                    <Card>
                        <SigningWizard target={{ kind: "files", visitor: user === null }} active />
                    </Card>
                    <Card title={t`Що варто знати`}>
                        <ul className={styles.list}>
                            <li>{t`Потрібен файл ключа від надавача електронних довірчих послуг, наприклад Key-6.dat або .pfx, і пароль до нього.`}</li>
                            <li>
                                {t`Підпис файловим ключем — удосконалений (УЕП), що базується на кваліфікованому сертифікаті. Якщо отримувач вимагає кваліфікований підпис (КЕП), уточніть, чи прийме він такий.`}
                            </li>
                            <li>{t`Кабінет не зберігає ані файлу, ані підпису: завантажте підписаний файл, перш ніж закрити сторінку.`}</li>
                            <li>
                                {t`Через сервер кабінету йдуть лише службові запити до Вашого надавача: пошук сертифіката, його чинність і позначка часу. Файлу в них немає.`}
                            </li>
                        </ul>
                    </Card>
                </>
            )}
            {info.data?.externalSigning && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Вас запросили підписати документ листом?`}{" "}
                    <Link className={[layout.link, styles.ownLine].join(" ")} to="/sign">
                        {t`Ввести код запрошення`}
                    </Link>
                </p>
            )}
        </PublicPage>
    );
}
