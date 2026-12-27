import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Building2, Unlink } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { SignInLinkDto } from "@/shared/api/schema";
import { pageOf } from "@/shared/lib/pagedList";
import { insideQuotes } from "@/shared/lib/quotes";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { Icon } from "@/shared/ui/Icon";
import { List, ListItem } from "@/shared/ui/List";
import { Pager } from "@/shared/ui/Pager";
import { toast } from "@/shared/ui/Toast";
import { profileApi, signInLinksQuery } from "@/features/profile/api/profileApi";
import styles from "./SignInLinksCard.module.css";

/**
 * The providers the person signs in through instead of the password; no card when there are none (a sign-in links them).
 * @returns The card, or nothing.
 */
export function SignInLinksCard() {
    const { t } = useLingui();
    const links = useQuery(signInLinksQuery);
    const [page, setPage] = useState(1);
    if (!links.data?.length) {
        return null;
    }

    const listed = pageOf(links.data, page, 10);
    return (
        <Card
            className={styles.card}
            title={t`Вхід через організацію`}
            subtitle={t`Обліковий запис Вашої організації, яким Ви входите замість пароля КОД.`}
        >
            <List>
                {listed.items.map((link) => (
                    <LinkRow key={link.provider} link={link} />
                ))}
            </List>
            <Pager page={listed.page} pageSize={listed.pageSize} totalCount={listed.totalCount} onPage={setPage} />
        </Card>
    );
}

/**
 * A provider of the list.
 * @param props The link.
 * @returns The row.
 */
function LinkRow({ link }: { readonly link: SignInLinkDto }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    const name = insideQuotes(link.name);

    /**
     * Detaches the provider after a confirmation.
     */
    async function unlink(): Promise<void> {
        const confirmed = await confirm({
            title: t`Від'єднати вхід через «${name}»?`,
            text: link.isDirectory
                ? t`Наступний вхід із паролем каталогу під'єднає його знову.`
                : t`Переконайтеся, що знаєте пароль КОД або маєте ключ доступу. Наступний вхід через провайдера під'єднає його знову.`,
            confirmText: t`Від'єднати`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        setBusy(true);
        try {
            await profileApi.removeSignInLink(link.provider);
            toast(t`Вхід через провайдера від'єднано`);
            // The pressed button goes with its row.
            document.querySelector<HTMLElement>("h1")?.focus({ preventScroll: true });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося від'єднати провайдера. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
            await queryClient.invalidateQueries({ queryKey: signInLinksQuery.queryKey });
        }
    }

    return (
        <ListItem
            start={<Icon icon={Building2} />}
            title={link.name}
            end={
                <Button variant="ghost" size="sm" icon={Unlink} iconOnly busy={busy} onClick={() => void unlink()}>
                    {t`Від'єднати «${name}»`}
                </Button>
            }
        />
    );
}
