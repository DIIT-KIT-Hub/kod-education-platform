import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { BookMarked, Pencil } from "lucide-react";
import { useState } from "react";
import { Link } from "react-router";
import type { RegistrationDetailsDto } from "@/shared/api/schema";
import { correspondenceWayNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { PersonName } from "@/shared/ui/PersonName";
import { documentRegistrationQuery } from "@/features/documents/api/registrationApi";
import { RegistrationDialog } from "./RegistrationDialog";
import styles from "./Registration.module.css";

/**
 * The registration of a document on its card: what the journal says of it, that it waits for its index, and for a
 * registrar the buttons to register it or to change the facts.
 * @param props The document.
 * @returns The card, or nothing while no journal has to do with the document.
 */
export function DocumentRegistration({ documentId }: { readonly documentId: string }) {
    const { t } = useLingui();
    const state = useQuery(documentRegistrationQuery(documentId)).data;
    const [open, setOpen] = useState(false);
    const [round, setRound] = useState(0);
    if (!state || !(state.registration || state.awaits || state.canRegister)) {
        return null;
    }

    const { registration, awaits, canRegister, canChange } = state;

    /**
     * Opens the window with a fresh form.
     */
    function start(): void {
        setRound((value) => value + 1);
        setOpen(true);
    }

    return (
        <Card title={t`Реєстрація`}>
            <div className={layout.stack}>
                {registration && <Facts registration={registration} />}
                {!registration && (
                    <p className={[layout.textSm, layout.muted].join(" ")}>
                        {awaits
                            ? t`Маршрут завершено. Номер з'явиться, коли документ зареєструють у журналі.`
                            : t`Документа ще немає в журналах реєстрації.`}
                    </p>
                )}
                {(canRegister || canChange) && (
                    <div className={styles.actions}>
                        {canRegister && (
                            <Button size="sm" variant={awaits ? "primary" : "secondary"} icon={BookMarked} onClick={start}>
                                {t`Зареєструвати`}
                            </Button>
                        )}
                        {canChange && (
                            <Button size="sm" variant="secondary" icon={Pencil} onClick={start}>
                                {t`Змінити відомості`}
                            </Button>
                        )}
                    </div>
                )}
            </div>
            {(canRegister || canChange) && (
                <RegistrationDialog key={round} documentId={documentId} state={state} open={open} onClose={() => setOpen(false)} />
            )}
        </Card>
    );
}

/**
 * What the journal says of the document. A person of another organization is told only the index and the date.
 * @param props The line of the journal.
 * @returns The facts.
 */
function Facts({ registration }: { readonly registration: RegistrationDetailsDto }) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const { journalId, journalName, registrar, way, flow } = registration;
    const readsBooks = hasPermission(user, Permissions.documentsRegister) || hasPermission(user, Permissions.documentsManage);
    const outgoing = flow === "Outgoing";
    return (
        <DescriptionList
            items={[
                [
                    t`Індекс`,
                    <span key="index" className={styles.index}>
                        {registration.index}
                    </span>,
                ],
                [t`Дата реєстрації`, formatDay(registration.registeredOn)],
                [
                    t`Журнал`,
                    journalId && readsBooks ? (
                        <Link key="journal" className={layout.link} to={`/documents/journals/${journalId}`}>
                            {journalName}
                        </Link>
                    ) : (
                        journalName
                    ),
                ],
                [outgoing ? t`Адресат` : t`Кореспондент`, registration.correspondentName],
                [t`Номер кореспондента`, registration.correspondentNumber],
                [t`Дата кореспондента`, registration.correspondentDate && formatDay(registration.correspondentDate)],
                [outgoing ? t`Спосіб надсилання` : t`Спосіб надходження`, way && t(correspondenceWayNames[way])],
                [t`Короткий зміст`, registration.summary],
                [t`Аркушів`, registration.sheetCount],
                [t`Додатків`, registration.annexCount],
                [
                    t`Зареєстровано`,
                    journalId &&
                        (registrar ? (
                            <PersonName key="registrar" name={registrar.fullName} photoId={registrar.photoId} />
                        ) : (
                            t`Автоматично, після завершення маршруту`
                        )),
                ],
            ]}
        />
    );
}
