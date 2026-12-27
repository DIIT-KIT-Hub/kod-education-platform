import { useLingui } from "@lingui/react/macro";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Ban, KeyRound } from "lucide-react";
import type { ReactNode } from "react";
import { describeError } from "@/shared/api/problem";
import type { ApiKeyDto } from "@/shared/api/schema";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import { momentOf } from "@/shared/lib/sorting";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { toast } from "@/shared/ui/Toast";
import { integrationKeys, integrationsApi } from "@/features/integrations/api/integrationsApi";
import { isInForce, keyEnds } from "@/features/integrations/lib/display";
import styles from "./integrations.module.css";

/**
 * Props of {@link ApiKeyTable}.
 */
export interface ApiKeyTableProps {
    /** The keys. */
    readonly keys: readonly ApiKeyDto[];
    /** Whether they are other people's: the owner is shown and an administrator revokes them. */
    readonly members?: boolean;
    /** The text of an empty list. */
    readonly emptyText: string;
    /** What to do about an empty list. */
    readonly emptyAction?: ReactNode;
}

/**
 * A table of API keys, those in force first until a column is chosen to sort by.
 * @param props The props.
 * @returns The table.
 */
export function ApiKeyTable({ keys, members = false, emptyText, emptyAction }: ApiKeyTableProps) {
    const { t } = useLingui();
    const ordered = keys.toSorted((left, right) => Number(isInForce(right)) - Number(isInForce(left)));
    const severalOrganizations = new Set(keys.map((key) => key.organizationCode)).size > 1;

    const columns: ListColumn<ApiKeyDto>[] = [
        {
            key: "name",
            title: t`Ключ`,
            primary: true,
            sortValue: (key) => key.name,
            render: (key) => (
                <>
                    <span className={styles.cellTitle}>{key.name}</span>
                    <span className={styles.cellLine}>
                        <KeyState apiKey={key} /> <span className={styles.code}>{`${key.beginning}…`}</span>
                    </span>
                </>
            ),
        },
        ...(members
            ? [
                  {
                      key: "owner",
                      title: t`Власник`,
                      sortValue: (key: ApiKeyDto) => key.ownerName,
                      render: (key: ApiKeyDto) => key.ownerName,
                  },
              ]
            : []),
        ...(!members && severalOrganizations
            ? [
                  {
                      key: "organization",
                      title: t`Організація`,
                      sortValue: (key: ApiKeyDto) => key.organizationName,
                      render: (key: ApiKeyDto) => key.organizationName,
                  },
              ]
            : []),
        { key: "scopes", title: t`Дозволи`, width: 28, sortValue: scopesText, render: scopesText },
        {
            key: "created",
            title: t`Створено`,
            numeric: true,
            sortValue: (key) => momentOf(key.createdAt),
            render: (key) => <Moment at={key.createdAt} />,
        },
        {
            key: "expires",
            title: t`Діє до`,
            numeric: true,
            sortValue: (key) => momentOf(key.expiresAt),
            render: (key) => <Moment at={key.expiresAt} />,
        },
        {
            key: "used",
            title: t`Останнє використання`,
            numeric: true,
            sortValue: (key) => momentOf(key.lastUsedAt),
            render: (key) =>
                key.lastUsedAt === null ? (
                    t`Ще не використовувався`
                ) : (
                    <>
                        <Moment at={key.lastUsedAt} />
                        {key.lastUsedAddress && (
                            <span className={styles.cellLine}>
                                <span className={styles.code}>{key.lastUsedAddress}</span>
                            </span>
                        )}
                    </>
                ),
        },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (key) => (isInForce(key) ? <RevokeButton apiKey={key} members={members} /> : null),
        },
    ];

    return (
        <DataGrid
            columns={columns}
            rows={ordered}
            rowKey={(key) => key.id}
            caption={members ? t`Ключі API працівників` : t`Мої ключі API`}
            emptyIcon={KeyRound}
            emptyTitle={t`Ключів API ще немає`}
            emptyText={emptyText}
            emptyAction={emptyAction}
        />
    );
}

/**
 * The permissions of a key as the table shows them.
 * @param key The key.
 * @returns Their titles.
 */
function scopesText(key: ApiKeyDto): string {
    return key.scopes.map((scope) => scope.title).join(", ");
}

/**
 * A day, with its time in the tooltip.
 * @param props The moment.
 * @returns The day.
 */
function Moment({ at }: { readonly at: string }) {
    return (
        <time dateTime={at} title={formatDateTime(at)}>
            {formatDay(at)}
        </time>
    );
}

/**
 * Whether a key works, or why it does not.
 * @param props The key.
 * @returns The badge.
 */
function KeyState({ apiKey }: { readonly apiKey: ApiKeyDto }) {
    const { t } = useLingui();
    if (isInForce(apiKey)) {
        return <Badge tone="outline">{t`Чинний`}</Badge>;
    }

    return <Badge>{t(keyEnds[apiKey.endReason ?? "Expired"])}</Badge>;
}

/**
 * The button that revokes a key after a question.
 * @param props The key and whose it is.
 * @returns The button.
 */
function RevokeButton({ apiKey, members }: { readonly apiKey: ApiKeyDto; readonly members: boolean }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const name = insideQuotes(apiKey.name);
    const revoke = useMutation({
        mutationFn: () => (members ? integrationsApi.revokeMemberKey(apiKey.id) : integrationsApi.revokeKey(apiKey.id)),
        onSuccess: async () => {
            // The pressed button goes with the key's state.
            document.querySelector<HTMLElement>("h1")?.focus();
            await queryClient.invalidateQueries({ queryKey: integrationKeys.keys });
            toast(t`Ключ відкликано`);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося відкликати ключ. Спробуйте ще раз.`), { tone: "error" }),
    });

    /**
     * Asks and revokes.
     */
    async function ask(): Promise<void> {
        const confirmed = await confirm({
            title: t`Відкликати ключ «${name}»?`,
            text: t`Програма, яка ним користується, одразу втратить доступ. Повернути ключ не можна — лише створити новий.`,
            confirmText: t`Відкликати ключ`,
            danger: true,
        });
        if (confirmed) {
            revoke.mutate();
        }
    }

    return (
        <Button variant="ghost" size="sm" icon={Ban} iconOnly busy={revoke.isPending} onClick={() => void ask()}>
            {t`Відкликати ключ «${name}»`}
        </Button>
    );
}
