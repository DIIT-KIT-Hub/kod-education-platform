import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Unlink } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { UserSignInLinkDto } from "@/shared/api/schema";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { toast } from "@/shared/ui/Toast";
import { PagedItems } from "@/shared/ui/PagedItems";
import { signInProvidersApi, userSignInLinksQuery } from "@/features/admin/api/signInProvidersApi";

/**
 * The providers an account is linked with, on the card of its security; nothing when there are none.
 * @param props The account.
 * @returns The links with a button to detach each.
 */
export function UserSignInLinks({ userId }: { readonly userId: string }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const links = useQuery(userSignInLinksQuery(userId));
    const [busy, setBusy] = useState(false);

    /**
     * Detaches a provider after a confirmation.
     * @param link The link.
     */
    async function unlink(link: UserSignInLinkDto): Promise<void> {
        const name = insideQuotes(link.name);
        const confirmed = await confirm({
            title: t`Від'єднати вхід через «${name}»?`,
            text: t`Щоб людина більше не входила цим способом, закрийте їй доступ також у провайдера: інакше наступний вхід під'єднає його знову.`,
            confirmText: t`Від'єднати`,
            danger: true,
        });
        if (!confirmed) {
            return;
        }

        setBusy(true);
        try {
            await signInProvidersApi.unlink(userId, link.provider);
            toast(t`Вхід через провайдера від'єднано`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося від'єднати провайдера. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
            await queryClient.invalidateQueries({ queryKey: userSignInLinksQuery(userId).queryKey });
        }
    }

    return (
        <PagedItems bare items={links.data ?? []}>
            {(shown) =>
                shown.map((link) => (
                    <div key={link.provider} className={layout.rowBetween}>
                        <span>{t`Вхід через: ${link.name}`}</span>
                        <Button variant="secondary" size="sm" icon={Unlink} disabled={busy} onClick={() => void unlink(link)}>
                            {t`Від'єднати`}
                        </Button>
                    </div>
                ))
            }
        </PagedItems>
    );
}
