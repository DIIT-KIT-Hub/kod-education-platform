import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CircleCheck, CircleOff, Pencil, Trash2 } from "lucide-react";
import { useState } from "react";
import { useNavigate, useParams } from "react-router";
import { isRefusal } from "@/shared/api/loadErrors";
import { describeError } from "@/shared/api/problem";
import type { CounterpartyDetailsDto } from "@/shared/api/schema";
import { counterpartyKindNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { toast } from "@/shared/ui/Toast";
import {
    counterpartiesApi,
    counterpartyKeys,
    counterpartyQuery,
    refreshCounterparties,
} from "@/features/counterparties/api/counterpartiesApi";
import { CounterpartyDocuments } from "@/features/counterparties/components/CounterpartyDocuments";
import { CounterpartyMissing } from "@/features/counterparties/components/CounterpartyMissing";
import styles from "./counterparties.module.css";

/**
 * The card of a counterparty: what is known of it, its people and the documents that name it.
 * @returns The page.
 */
export function CounterpartyPage() {
    const { id = "" } = useParams();
    const counterparty = useQuery(counterpartyQuery(id));
    if (counterparty.isPending) {
        return <SkeletonPage />;
    }

    // A refresh that merely failed keeps what is shown; a refusal means the item is gone or no longer the person's.
    if (!counterparty.data || isRefusal(counterparty.error)) {
        return <CounterpartyMissing error={counterparty.error} />;
    }

    return <CounterpartyView key={counterparty.data.id} counterparty={counterparty.data} />;
}

/**
 * Props of the parts of the card.
 */
interface CounterpartyProps {
    /** The counterparty. */
    readonly counterparty: CounterpartyDetailsDto;
}

/**
 * The loaded card.
 * @param props The counterparty.
 * @returns The view.
 */
function CounterpartyView({ counterparty }: CounterpartyProps) {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [params] = useViewParams();
    const [running, setRunning] = useState<"status" | "delete" | null>(null);
    const seesDocuments = hasPermission(useCurrentUser(), Permissions.documentsView);
    const documents = seesDocuments && params.get("tab") === "documents";
    const { id, isActive, canManage, canDelete } = counterparty;
    const name = insideQuotes(counterparty.name);

    /**
     * Offers the counterparty to authors again, or stops offering it after a confirmation.
     */
    async function toggleActive(): Promise<void> {
        const agreed =
            !isActive ||
            (await confirm({
                title: t`Зробити контрагента неактивним?`,
                text: t`Контрагента «${name}» більше не пропонуватимуть у нових документах. У наявних він залишиться.`,
                confirmText: t`Зробити неактивним`,
            }));
        if (!agreed) {
            return;
        }

        setRunning("status");
        try {
            await counterpartiesApi.setActive(id, !isActive);
            await refreshCounterparties(queryClient);
            toast(isActive ? t`Контрагент тепер неактивний` : t`Контрагент знову активний`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося змінити статус контрагента. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setRunning(null);
        }
    }

    /**
     * Deletes the counterparty after a confirmation.
     */
    async function remove(): Promise<void> {
        const agreed = await confirm({
            title: t`Видалити контрагента?`,
            text: t`Контрагента «${name}» і його контактних осіб буде видалено назавжди.`,
            confirmText: t`Видалити`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setRunning("delete");
        try {
            await counterpartiesApi.remove(id);
            toast(t`Контрагента видалено`);
            await navigate("/counterparties", { replace: true });
            // Only now: the card that is still open would read a counterparty that is gone.
            queryClient.removeQueries({ queryKey: counterpartyKeys.details(id) });
            await refreshCounterparties(queryClient);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося видалити контрагента. Спробуйте ще раз.`), { tone: "error" });
            setRunning(null);
        }
    }

    return (
        <>
            <PageHeader
                title={counterparty.name}
                breadcrumbs={[{ text: t`Контрагенти`, to: "/counterparties" }, { text: counterparty.shortName ?? counterparty.name }]}
                actions={
                    canManage && (
                        <>
                            {canDelete && (
                                <Button
                                    variant="dangerQuiet"
                                    icon={Trash2}
                                    busy={running === "delete"}
                                    disabled={running !== null}
                                    onClick={() => void remove()}
                                >
                                    {t`Видалити`}
                                </Button>
                            )}
                            <Button
                                variant="secondary"
                                icon={isActive ? CircleOff : CircleCheck}
                                busy={running === "status"}
                                disabled={running !== null}
                                onClick={() => void toggleActive()}
                            >
                                {isActive ? t`Зробити неактивним` : t`Зробити активним`}
                            </Button>
                            <ButtonLink to={`/counterparties/${id}/edit`} icon={Pencil}>
                                {t`Редагувати`}
                            </ButtonLink>
                        </>
                    )
                }
            >
                <div className={layout.cluster}>
                    <Badge>{t(counterpartyKindNames[counterparty.kind])}</Badge>
                    {!isActive && <Badge tone="dashed">{t`Неактивний`}</Badge>}
                </div>
            </PageHeader>

            {seesDocuments && (
                <Tabs label={t`Розділи картки контрагента`}>
                    <Tab to="?tab=details" active={!documents}>
                        {t`Відомості`}
                    </Tab>
                    <Tab to="?tab=documents" active={documents}>
                        {t`Документи`}
                    </Tab>
                </Tabs>
            )}

            {documents ? <CounterpartyDocuments id={id} /> : <CounterpartyFacts counterparty={counterparty} />}
        </>
    );
}

/**
 * What is known of a counterparty, and its people.
 * @param props The counterparty.
 * @returns The cards.
 */
function CounterpartyFacts({ counterparty }: CounterpartyProps) {
    const { t } = useLingui();
    const { contacts } = counterparty;
    return (
        <div className={layout.stackLg}>
            <Card title={t`Реквізити`}>
                <DescriptionList
                    items={[
                        [t`Повна назва`, counterparty.name],
                        [t`Коротка назва`, counterparty.shortName],
                        [
                            counterparty.kind === "LegalEntity" ? t`Код ЄДРПОУ` : t`РНОКПП`,
                            counterparty.code && <span className={layout.mono}>{counterparty.code}</span>,
                        ],
                        [t`Адреса`, counterparty.address && <span className={styles.text}>{counterparty.address}</span>],
                        [t`Примітка`, counterparty.note && <span className={styles.text}>{counterparty.note}</span>],
                        [t`Додано`, formatDay(counterparty.createdAt)],
                    ]}
                />
            </Card>
            <Card title={t`Контактні особи`}>
                {contacts.length === 0 ? (
                    <p className={layout.muted}>{t`Контактних осіб не вказано.`}</p>
                ) : (
                    <ul className={styles.contacts}>
                        {contacts.map((contact) => (
                            <li key={contact.id} className={styles.contact}>
                                <span className={layout.strong}>{contact.fullName}</span>
                                {contact.position && <span className={[layout.textSm, layout.muted].join(" ")}>{contact.position}</span>}
                                {contact.email && (
                                    <a className={layout.link} href={`mailto:${contact.email}`}>
                                        {contact.email}
                                    </a>
                                )}
                                {contact.phone && (
                                    <a className={layout.link} href={`tel:${contact.phone.replaceAll(/[^+\d]/g, "")}`}>
                                        {contact.phone}
                                    </a>
                                )}
                                {contact.note && <span className={layout.textSm}>{contact.note}</span>}
                            </li>
                        ))}
                    </ul>
                )}
            </Card>
        </div>
    );
}
