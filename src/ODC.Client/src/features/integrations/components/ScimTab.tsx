import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Ban, Plus, RefreshCw, Users } from "lucide-react";
import { useState, type ReactNode } from "react";
import { describeError } from "@/shared/api/problem";
import type { ScimConnectionDto, ScimTokenDto } from "@/shared/api/schema";
import { formatDateTime, formatDay } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import { momentOf } from "@/shared/lib/sorting";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";
import { CopyButton } from "@/shared/ui/CopyButton";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { scimApi, scimConnectionsQuery, scimKey, scimOptionsQuery } from "@/features/integrations/api/scimApi";
import styles from "./integrations.module.css";
import { ScimDialog } from "./ScimDialog";
import { SecretDialog } from "./SecretDialog";

/**
 * The connections of the organization's identity system: the list, the form of a new one and its token, shown once.
 * @returns The tab.
 */
export function ScimTab() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const connections = useQuery(scimConnectionsQuery);
    const options = useQuery(scimOptionsQuery);
    const [creating, setCreating] = useState(false);
    const [issued, setIssued] = useState<ScimTokenDto | null>(null);

    if (connections.isPending || options.isPending) {
        return <SkeletonTable rows={3} columns={4} />;
    }

    if (!connections.data || !options.data) {
        // The reason is a toast (the query client).
        return null;
    }

    const most = options.data.maxPerOrganization;
    const full = connections.data.filter((connection) => connection.endedAt === null).length >= most;
    const create = !full && (
        <Button icon={Plus} onClick={() => setCreating(true)}>
            {t`Створити з'єднання`}
        </Button>
    );

    /**
     * Shows a new token and reads the list again.
     * @param token The token.
     */
    function show(token: ScimTokenDto): void {
        setCreating(false);
        setIssued(token);
        void queryClient.invalidateQueries({ queryKey: scimKey });
    }

    return (
        <div className={layout.stack}>
            <div className={styles.intro}>
                <p className={layout.muted}>
                    {full
                        ? t`Чинних з'єднань уже ${most} — це найбільша кількість. Щоб створити нове, відкличте зайве.`
                        : t`Система, у якій організація веде облік працівників, сама створює, змінює та блокує їхні облікові записи тут.`}
                </p>
                {connections.data.length > 0 && create}
            </div>
            <ConnectionTable
                connections={connections.data}
                lifetimeDays={options.data.defaultLifetimeDays}
                emptyAction={create}
                onRenewed={show}
            />
            <ScimDialog open={creating} options={options.data} onClose={() => setCreating(false)} onCreated={show} />
            <SecretDialog
                secret={issued?.token ?? null}
                title={t`Токен створено`}
                text={t`Вставте токен і адресу SCIM у налаштування системи організації.`}
                onClose={() => setIssued(null)}
            >
                {issued && (
                    <div className={layout.stackSm}>
                        <p>{t`Адреса SCIM`}</p>
                        <code className={styles.secret}>{issued.baseUrl}</code>
                        <div>
                            <CopyButton value={issued.baseUrl}>{t`Скопіювати адресу`}</CopyButton>
                        </div>
                    </div>
                )}
            </SecretDialog>
        </div>
    );
}

/**
 * Props of {@link ConnectionTable}.
 */
interface ConnectionTableProps {
    /** The connections. */
    readonly connections: readonly ScimConnectionDto[];
    /** The life of a renewed token. */
    readonly lifetimeDays: number;
    /** What to do about an empty list. */
    readonly emptyAction: ReactNode;
    /** Called with the new token of a connection. */
    readonly onRenewed: (token: ScimTokenDto) => void;
}

/**
 * A table of connections, those not revoked first until a column is chosen to sort by.
 * @param props The props.
 * @returns The table.
 */
function ConnectionTable({ connections, lifetimeDays, emptyAction, onRenewed }: ConnectionTableProps) {
    const { t } = useLingui();
    const ordered = connections.toSorted((left, right) => Number(left.endedAt !== null) - Number(right.endedAt !== null));
    const columns: ListColumn<ScimConnectionDto>[] = [
        {
            key: "name",
            title: t`З'єднання`,
            primary: true,
            sortValue: (connection) => connection.name,
            render: (connection) => (
                <>
                    <span className={styles.cellTitle}>{connection.name}</span>
                    <span className={styles.cellLine}>
                        <ConnectionState connection={connection} /> <span className={styles.code}>{`${connection.beginning}…`}</span>
                    </span>
                </>
            ),
        },
        {
            key: "unit",
            title: t`Підрозділ`,
            sortValue: (connection) => connection.unitName,
            render: (connection) => connection.unitName || t`Підрозділу вже немає`,
        },
        {
            key: "role",
            title: t`Роль`,
            sortValue: (connection) => connection.roleName,
            render: (connection) => connection.roleName || t`Ролі вже немає`,
        },
        {
            key: "expires",
            title: t`Токен діє до`,
            numeric: true,
            sortValue: (connection) => momentOf(connection.expiresAt),
            render: (connection) => <Moment at={connection.expiresAt} />,
        },
        {
            key: "used",
            title: t`Останнє використання`,
            numeric: true,
            sortValue: (connection) => momentOf(connection.lastUsedAt),
            render: (connection) => (connection.lastUsedAt === null ? t`Ще не використовувалося` : <Moment at={connection.lastUsedAt} />),
        },
        {
            key: "actions",
            title: t`Дії`,
            actions: true,
            render: (connection) =>
                connection.endedAt === null ? (
                    <ConnectionActions connection={connection} lifetimeDays={lifetimeDays} onRenewed={onRenewed} />
                ) : null,
        },
    ];

    return (
        <DataGrid
            columns={columns}
            rows={ordered}
            rowKey={(connection) => connection.id}
            caption={t`З'єднання SCIM організації`}
            emptyIcon={Users}
            emptyTitle={t`З'єднань SCIM ще немає`}
            emptyText={t`Створіть з'єднання, якщо працівники мають з'являтися в кабінеті з Entra ID, Okta чи іншої системи з підтримкою SCIM 2.0.`}
            emptyAction={emptyAction}
        />
    );
}

/**
 * A moment by its day, with the time in the tooltip.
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
 * Whether a connection works, or why it does not.
 * @param props The connection.
 * @returns The badge.
 */
function ConnectionState({ connection }: { readonly connection: ScimConnectionDto }) {
    const { t } = useLingui();
    if (connection.endedAt !== null) {
        return <Badge>{t`З'єднання відкликано`}</Badge>;
    }

    return new Date(connection.expiresAt) > new Date() ? (
        <Badge tone="outline">{t`Працює`}</Badge>
    ) : (
        <Badge tone="danger">{t`Строк дії токена минув`}</Badge>
    );
}

/**
 * The buttons of a connection: a new token and the end of it, each after a question.
 * @param props The connection, the life of a new token, and what to call with it.
 * @returns The buttons.
 */
function ConnectionActions({
    connection,
    lifetimeDays,
    onRenewed,
}: { readonly connection: ScimConnectionDto } & Pick<ConnectionTableProps, "lifetimeDays" | "onRenewed">) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const name = insideQuotes(connection.name);
    const renew = useMutation({
        mutationFn: () => scimApi.renew(connection.id, lifetimeDays),
        onSuccess: onRenewed,
        onError: (failure) => toast(describeError(failure, t`Не вдалося видати новий токен. Спробуйте ще раз.`), { tone: "error" }),
    });
    const revoke = useMutation({
        mutationFn: () => scimApi.revoke(connection.id),
        onSuccess: async () => {
            // The pressed button goes with the connection's state.
            document.querySelector<HTMLElement>("h1")?.focus();
            await queryClient.invalidateQueries({ queryKey: scimKey });
            toast(t`З'єднання відкликано`);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося відкликати з'єднання. Спробуйте ще раз.`), { tone: "error" }),
    });

    /**
     * Asks and issues a new token.
     */
    async function askToRenew(): Promise<void> {
        const confirmed = await confirm({
            title: t`Видати новий токен для «${name}»?`,
            text: t`Попередній токен одразу перестане діяти. Новий працюватиме стільки днів: ${lifetimeDays}.`,
            confirmText: t`Видати новий токен`,
        });
        if (confirmed) {
            renew.mutate();
        }
    }

    /**
     * Asks and revokes.
     */
    async function askToRevoke(): Promise<void> {
        const confirmed = await confirm({
            title: t`Відкликати з'єднання «${name}»?`,
            text: t`Система організації одразу втратить доступ. Створені нею облікові записи залишаться, і керуватимете ними Ви.`,
            confirmText: t`Відкликати з'єднання`,
            danger: true,
        });
        if (confirmed) {
            revoke.mutate();
        }
    }

    return (
        <span className={styles.rowTools}>
            <Button variant="ghost" size="sm" icon={RefreshCw} iconOnly busy={renew.isPending} onClick={() => void askToRenew()}>
                {t`Видати новий токен для «${name}»`}
            </Button>
            <Button variant="ghost" size="sm" icon={Ban} iconOnly busy={revoke.isPending} onClick={() => void askToRevoke()}>
                {t`Відкликати з'єднання «${name}»`}
            </Button>
        </span>
    );
}
