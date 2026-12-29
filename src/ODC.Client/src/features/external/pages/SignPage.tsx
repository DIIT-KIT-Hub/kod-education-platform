import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { LogOut, RotateCw, ShieldAlert, TimerOff } from "lucide-react";
import { useEffect, useState } from "react";
import { Link, useLocation, useNavigate } from "react-router";
import { describeError } from "@/shared/api/problem";
import { signingPageInfoQuery } from "@/shared/api/signingPageInfo";
import { usePageHold } from "@/shared/session/identity";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { externalDocumentQuery, externalSessionQuery, readVisitAgain } from "@/features/external/api/externalSigningApi";
import { CodeForm } from "@/features/external/components/CodeForm";
import { PublicHeading, PublicPage } from "@/features/external/components/PublicPage";
import styles from "@/features/external/components/PublicPage.module.css";
import { Visit, type VisitEnd } from "@/features/external/components/Visit";
import { codeOfFragment } from "@/features/external/lib/invitationCode";

/**
 * The page a letter of invitation leads to: a person without an account enters the code, proves who they are with their
 * key, reads the document and signs it or refuses. The code stands in the fragment of the address, which the page takes
 * away at once, so it stays neither in the address bar nor in the browser's history.
 * @returns The page.
 */
export function SignPage() {
    const { t } = useLingui();
    const { hash, pathname, search } = useLocation();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const session = useQuery(externalSessionQuery);
    const info = useQuery(signingPageInfoQuery);
    const [code, setCode] = useState("");
    // A code of a letter is asked for even while an earlier visit is open: it may be another invitation.
    const [asking, setAsking] = useState(false);
    const [end, setEnd] = useState<VisitEnd | null>(null);
    const [round, setRound] = useState(0);
    // The visit has an identity of its own and shows nothing of the cabinet's: a sign-in in another tab must take neither
    // the read key nor the document away (review R6-E01).
    usePageHold();

    const brought = codeOfFragment(hash);
    if (brought && !(asking && brought === code)) {
        setCode(brought);
        setAsking(true);
        setEnd(null);
    }

    useEffect(() => {
        if (hash) {
            void navigate({ pathname, search }, { replace: true });
        }
    }, [hash, navigate, pathname, search]);

    /**
     * Goes on once the server took the code: the visit has another identity, so everything read before is forgotten.
     */
    async function enter(): Promise<void> {
        queryClient.removeQueries({ queryKey: externalDocumentQuery.queryKey });
        await readVisitAgain(queryClient);
        setRound((value) => value + 1);
        setCode("");
        setAsking(false);
        setEnd(null);
    }

    /**
     * Shows how the visit ended. The next code needs the token of whoever the browser is now; after a refusal none is asked
     * for, so a visit that cannot be read then does not take the answer off the page.
     * @param how How it ended.
     */
    function finish(how: VisitEnd): void {
        setEnd(how);
        queryClient.removeQueries({ queryKey: externalDocumentQuery.queryKey });
        void (how === "refused" ? queryClient.refetchQueries({ queryKey: externalSessionQuery.queryKey }) : readVisitAgain(queryClient));
    }

    if (session.error && !session.data) {
        return (
            <PublicPage>
                <DocumentTitle>{t`Підписання за запрошенням`}</DocumentTitle>
                <Card>
                    <EmptyState
                        page
                        icon={ShieldAlert}
                        title={t`Сторінка зараз недоступна`}
                        text={describeError(session.error, t`Спробуйте ще раз трохи пізніше.`)}
                    >
                        <Button icon={RotateCw} busy={session.isFetching} onClick={() => void session.refetch()}>
                            {t`Спробувати ще раз`}
                        </Button>
                    </EmptyState>
                </Card>
            </PublicPage>
        );
    }

    if (!session.data) {
        return (
            <PublicPage>
                <PublicHeading title={t`Підписання за запрошенням`} />
                <Card>
                    <SkeletonText lines={4} />
                </Card>
            </PublicPage>
        );
    }

    const { visit } = session.data;
    if (visit && !asking && !end) {
        return (
            <PublicPage>
                <Visit key={round} visit={visit} onEnd={finish} />
            </PublicPage>
        );
    }

    if (end === "refused") {
        return (
            <PublicPage>
                <PublicHeading title={t`Ви відмовилися від підпису`} focus>
                    {t`Автор отримав причину. Якщо він виправить документ і надішле його знову, Вам надійде новий лист.`}
                </PublicHeading>
            </PublicPage>
        );
    }

    const off = info.data?.externalSigning === false;
    return (
        <PublicPage home={off}>
            <PublicHeading title={t`Підписання за запрошенням`} focus={end !== null}>
                {!off && t`Введіть код із листа. Обліковий запис не потрібен: знадобиться лише Ваш ключ електронного підпису.`}
            </PublicHeading>
            {end === null && (
                <p className={layout.muted}>
                    {t`КОД — це кабінет організаційних документів. Організація, яка Вас запросила, веде в ньому свої документи й підписує їх.`}
                </p>
            )}
            {end === "closed" && (
                <Alert tone="danger" icon={TimerOff} title={t`Сеанс завершено`}>
                    {t`Минув час очікування або запрошення більше не діє. Введіть код ще раз; якщо він не підходить, зверніться до відправника.`}
                </Alert>
            )}
            {end === "left" && (
                <Alert icon={LogOut} title={t`Роботу із запрошенням завершено`}>
                    {t`Щоб повернутися до документа, введіть код із листа.`}
                </Alert>
            )}
            {off ? (
                <Alert tone="outline" title={t`Підписання за запрошенням вимкнено`}>
                    {t`Зверніться до людини, яка Вас запросила.`}
                </Alert>
            ) : (
                <CodeForm key={code} initial={code} onEntered={enter} />
            )}
            {!off && (
                <Card title={t`Що буде далі`}>
                    <ol className={styles.list}>
                        <li>
                            {t`Ви зчитаєте свій ключ і підпишете коротку заяву: так кабінет переконається, що запрошення надіслано саме Вам.`}
                        </li>
                        <li>{t`Відкриється документ: його можна прочитати й завантажити.`}</li>
                        <li>{t`Ви підпишете документ або відмовитеся й назвете причину.`}</li>
                    </ol>
                </Card>
            )}
            {info.data?.publicSigning && (
                <p className={[layout.textSm, layout.muted].join(" ")}>
                    {t`Запрошення немає, а треба підписати власний файл?`}{" "}
                    <Link className={[layout.link, styles.ownLine].join(" ")} to="/sign-file">
                        {t`Підписати файл без входу`}
                    </Link>
                </p>
            )}
            <p className={[layout.textSm, layout.muted].join(" ")}>
                <Link className={[layout.link, styles.ownLine].join(" ")} to="/about-emails">
                    {t`Як упізнати справжній лист кабінету`}
                </Link>
            </p>
        </PublicPage>
    );
}
