import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Ellipsis, LogOut, UserCog, UserMinus, UserPlus } from "lucide-react";
import { useState } from "react";
import { useNavigate } from "react-router";
import { isGone } from "@/shared/api/loadErrors";
import type { DealRoomDto, DealRoomMemberDto } from "@/shared/api/schema";
import { dealRoomRoleNames } from "@/shared/i18n/display";
import { formatDate } from "@/shared/i18n/format";
import { useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { MenuButton, type MenuAction } from "@/shared/ui/MenuButton";
import { PagedItems } from "@/shared/ui/PagedItems";
import { PersonName } from "@/shared/ui/PersonName";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { dealMembersQuery, dealsApi } from "@/features/deals/api/dealsApi";
import { useDealChange } from "@/features/deals/hooks/useDealChange";
import { AddMembersDialog } from "./AddMembersDialog";
import styles from "./deals.module.css";

/** What may be done with a person of a deal. */
type MemberAction = "lead" | "member" | "remove";

/**
 * The people of a deal. Whoever leads it adds people, changes their roles and takes them out; anyone may leave.
 * @param props The deal.
 * @returns The card.
 */
export function DealMembers({ deal }: { readonly deal: DealRoomDto }) {
    const { t } = useLingui();
    const user = useCurrentUser();
    const navigate = useNavigate();
    const run = useDealChange();
    const members = useQuery(dealMembersQuery(deal.id));
    const [adding, setAdding] = useState(false);
    const [busy, setBusy] = useState<string | null>(null);
    const people = (isGone(members.error) ? undefined : members.data) ?? [];
    const canAdd = deal.canLead && deal.state === "Open";

    /**
     * Carries out an action with a person.
     * @param member The person.
     * @param action The action.
     */
    async function act({ user: person }: DealRoomMemberDto, action: MemberAction): Promise<void> {
        if (action === "remove") {
            const agreed = await confirm({
                title: t`Вилучити учасника з угоди?`,
                text: t`${person.fullName} більше не побачить чату угоди й документів, доступних лише завдяки їй.`,
                confirmText: t`Вилучити`,
                danger: true,
            });
            if (!agreed) {
                return;
            }
        }

        setBusy(person.id);
        if (action === "remove") {
            await run(() => dealsApi.removeMember(deal.id, person.id), t`Учасника вилучено з угоди`);
        } else {
            await run(() => dealsApi.setRole(deal.id, person.id, action === "lead" ? "Lead" : "Member"), t`Роль змінено`);
        }

        setBusy(null);
    }

    /**
     * Leaves the deal. Whoever keeps the deals of its unit still sees it; for the others the page is gone.
     */
    async function leave(): Promise<void> {
        const agreed = await confirm({
            title: t`Вийти з угоди?`,
            text: t`Ви більше не побачите її чату й документів, доступних лише завдяки їй. Повернути Вас зможе ведучий.`,
            confirmText: t`Вийти з угоди`,
            danger: true,
        });
        if (!agreed) {
            return;
        }

        setBusy(user.id);
        const left = await run(() => dealsApi.removeMember(deal.id, user.id), t`Ви вийшли з угоди`);
        setBusy(null);
        if (left) {
            await navigate("/deals", { replace: true });
        }
    }

    /**
     * What may be done with a person.
     * @param member The person.
     * @returns The actions.
     */
    function actionsOf({ user: person, role, isGuest }: DealRoomMemberDto): MenuAction<MemberAction>[] {
        if (!deal.canLead) {
            return [];
        }

        return [
            ...(role === "Member" && !isGuest ? [{ value: "lead" as const, label: t`Зробити ведучим`, icon: UserCog }] : []),
            ...(role === "Lead" ? [{ value: "member" as const, label: t`Зробити учасником`, icon: UserCog }] : []),
            ...(person.id === user.id ? [] : [{ value: "remove" as const, label: t`Вилучити з угоди`, icon: UserMinus }]),
        ];
    }

    return (
        <Card
            title={t`Учасники`}
            actions={
                <>
                    {deal.myRole && (
                        <Button variant="dangerQuiet" icon={LogOut} busy={busy === user.id} onClick={() => void leave()}>
                            {t`Вийти з угоди`}
                        </Button>
                    )}
                    {canAdd && (
                        <Button icon={UserPlus} disabled={members.isPending} onClick={() => setAdding(true)}>
                            {t`Додати учасників`}
                        </Button>
                    )}
                </>
            }
        >
            {members.isPending && <SkeletonList rows={4} />}
            {people.length > 0 && (
                <PagedItems items={people}>
                    {(shown) => (
                        <ul className={styles.sheets}>
                            {shown.map((member) => {
                                const { user: person, position, role, isGuest, joinedAt } = member;
                                const actions = actionsOf(member);
                                const since = t`В угоді з ${formatDate(joinedAt)}`;
                                return (
                                    <li key={person.id} className={styles.sheet}>
                                        <span className={styles.sheetText}>
                                            <PersonName
                                                name={person.fullName}
                                                photoId={person.photoId}
                                                meta={[position, since].filter(Boolean).join(" · ")}
                                            />
                                        </span>
                                        <span className={layout.cluster}>
                                            {person.id === user.id && <Badge>{t`Ви`}</Badge>}
                                            {isGuest && <Badge tone="outline">{t`З іншої організації`}</Badge>}
                                            {role === "Lead" && <Badge tone="inverse">{t(dealRoomRoleNames.Lead)}</Badge>}
                                        </span>
                                        {actions.length > 0 && (
                                            <MenuButton
                                                label={t`Дії`}
                                                menuLabel={t`Дії з учасником: ${person.fullName}`}
                                                icon={Ellipsis}
                                                actions={actions}
                                                busy={busy === person.id}
                                                disabled={busy !== null && busy !== person.id}
                                                onChoose={(action) => void act(member, action)}
                                            />
                                        )}
                                    </li>
                                );
                            })}
                        </ul>
                    )}
                </PagedItems>
            )}
            {adding && (
                <AddMembersDialog roomId={deal.id} memberIds={people.map((member) => member.user.id)} onClose={() => setAdding(false)} />
            )}
        </Card>
    );
}
