import { useLingui } from "@lingui/react/macro";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { FileKey, FolderTree, LogIn, Pencil, Plus, Trash2 } from "lucide-react";
import { useState, type ReactNode } from "react";
import { describeError } from "@/shared/api/problem";
import type { SignInProviderDto } from "@/shared/api/schema";
import { formatDate, formatNumber } from "@/shared/i18n/format";
import { insideQuotes } from "@/shared/lib/quotes";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { confirm } from "@/shared/ui/ConfirmHost";
import { CopyButton } from "@/shared/ui/CopyButton";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { signInProvidersApi, signInProvidersQuery } from "@/features/admin/api/signInProvidersApi";
import { PagedItems } from "@/shared/ui/PagedItems";
import { SamlCertificates } from "@/features/admin/components/SamlCertificates";
import { SignInDirectoryDialog } from "@/features/admin/components/SignInDirectoryDialog";
import { SignInProviderDialog } from "@/features/admin/components/SignInProviderDialog";
import { SignInSamlDialog } from "@/features/admin/components/SignInSamlDialog";
import styles from "./SignInProvidersPage.module.css";

/**
 * The organizations' own sign-in providers and directories for a platform administrator: what to register at a provider, a card
 * per provider and the forms.
 * @returns The page.
 */
export function SignInProvidersPage() {
    const { t } = useLingui();
    const providers = useQuery(signInProvidersQuery);
    const hub = useAdminCrumbs();
    const [edited, setEdited] = useState<SignInProviderDto | "new" | null>(null);
    const [saml, setSaml] = useState<SignInProviderDto | "new" | null>(null);
    const [directory, setDirectory] = useState<SignInProviderDto | "new" | null>(null);
    const hosts = providers.data?.directoryHosts ?? [];
    const items = providers.data?.items ?? [];
    const limit = providers.data?.limit ?? 0;
    const full = items.length >= limit;
    const add = (
        <>
            <Button icon={Plus} disabled={full} onClick={() => setEdited("new")}>
                {t`Додати провайдера`}
            </Button>
            <Button variant="secondary" icon={FileKey} disabled={full} onClick={() => setSaml("new")}>
                {t`Додати провайдера SAML`}
            </Button>
            {hosts.length > 0 && (
                <Button variant="secondary" icon={FolderTree} disabled={full} onClick={() => setDirectory("new")}>
                    {t`Додати каталог`}
                </Button>
            )}
        </>
    );

    /**
     * Opens the form of the provider's kind.
     * @param provider The provider.
     */
    function edit(provider: SignInProviderDto): void {
        if (provider.kind === "Directory") {
            setDirectory(provider);
        } else if (provider.kind === "Saml") {
            setSaml(provider);
        } else {
            setEdited(provider);
        }
    }

    return (
        <>
            <PageHeader
                title={t`Провайдери входу`}
                subtitle={t`Люди входять обліковим записом своєї організації замість пароля КОД. Код автентифікатора потрібен, як і раніше.`}
                breadcrumbs={[...hub, { text: t`Провайдери входу` }]}
                actions={items.length > 0 && add}
            />

            {providers.isPending && <SkeletonList rows={3} framed />}
            {providers.data && (
                <div className={layout.stackLg}>
                    {full && (
                        <p
                            className={layout.muted}
                        >{t`Це найбільша кількість провайдерів: ${limit}. Щоб додати нового, видаліть непотрібного.`}</p>
                    )}
                    {items.length === 0 ? (
                        <Card>
                            <EmptyState
                                icon={LogIn}
                                title={t`Провайдерів ще немає`}
                                text={t`Підійде будь-який провайдер з OpenID Connect або SAML 2.0: Microsoft Entra ID, Google Workspace, Keycloak.`}
                            >
                                {add}
                            </EmptyState>
                        </Card>
                    ) : (
                        <PagedItems bare items={items}>
                            {(shown) => (
                                <ul className={styles.providers}>
                                    {shown.map((provider) => (
                                        <li key={provider.id}>
                                            <ProviderCard provider={provider} onEdit={() => edit(provider)} />
                                        </li>
                                    ))}
                                </ul>
                            )}
                        </PagedItems>
                    )}
                    <Card
                        title={t`Адреса повернення`}
                        subtitle={t`Вкажіть її в налаштуваннях провайдера (redirect URI). Вона одна для всіх провайдерів OpenID Connect.`}
                    >
                        <div>
                            <span className={styles.address}>{providers.data.redirectUri}</span>
                            <CopyButton value={providers.data.redirectUri}>{t`Скопіювати адресу`}</CopyButton>
                        </div>
                    </Card>
                    <Card title={t`Дані КОД для провайдера SAML`} subtitle={t`Вкажіть їх у провайдера або дайте йому адресу метаданих.`}>
                        <DescriptionList
                            items={[
                                [t`Entity ID (Audience)`, <ServiceAddress key="entity" value={providers.data.saml.entityId} />],
                                [t`Адреса відповіді (ACS URL)`, <ServiceAddress key="acs" value={providers.data.saml.acsUrl} />],
                                [t`Адреса метаданих КОД`, <ServiceAddress key="metadata" value={providers.data.saml.metadataUrl} />],
                            ]}
                        />
                    </Card>
                    {hosts.length === 0 && (
                        <p
                            className={layout.muted}
                        >{t`Вхід із паролем каталогу (Active Directory, OpenLDAP) вимкнено: оператор кабінету ще не дозволив жодного сервера каталогу.`}</p>
                    )}
                </div>
            )}
            <SignInProviderDialog provider={edited} onClose={() => setEdited(null)} />
            <SignInSamlDialog provider={saml} onClose={() => setSaml(null)} />
            <SignInDirectoryDialog directory={directory} hosts={hosts} onClose={() => setDirectory(null)} />
        </>
    );
}

/**
 * An address of the cabinet to give to a provider.
 * @param props The address.
 * @returns The address with a button that copies it.
 */
function ServiceAddress({ value }: { readonly value: string }) {
    const { t } = useLingui();
    return (
        <>
            <span className={styles.address}>{value}</span>
            <CopyButton value={value}>{t`Скопіювати`}</CopyButton>
        </>
    );
}

/**
 * What a card shows of a provider besides what every kind has.
 * @param provider The provider.
 * @returns The terms and their values.
 */
function useProviderDetails(provider: SignInProviderDto): readonly (readonly [string, ReactNode])[] {
    const { t } = useLingui();
    if (provider.kind === "Directory") {
        return [
            [t`Сервер каталогу`, provider.issuer],
            [t`Службовий обліковий запис (DN)`, provider.clientId],
            [t`Де шукати людей (базовий DN)`, provider.baseDn],
        ];
    }

    if (provider.kind === "Saml") {
        return [
            [t`Ідентифікатор провайдера (entity ID)`, provider.issuer],
            [t`Адреса входу (SSO URL)`, provider.saml?.ssoUrl],
            [t`Сертифікати підпису`, <SamlCertificates key="certificates" certificates={provider.saml?.certificates ?? []} />],
        ];
    }

    return [
        [t`Адреса провайдера (issuer)`, provider.issuer],
        [t`Ідентифікатор клієнта`, provider.clientId],
    ];
}

/**
 * One provider: whom it signs in and what to do with it.
 * @param props The provider and what opens its form.
 * @returns The card.
 */
function ProviderCard({ provider, onEdit }: { readonly provider: SignInProviderDto; readonly onEdit: () => void }) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const name = insideQuotes(provider.name);
    const details = useProviderDetails(provider);
    const remove = useMutation({
        mutationFn: () => signInProvidersApi.remove(provider.id),
        onSuccess: async () => {
            // The pressed button goes with its card.
            document.querySelector<HTMLElement>("h1")?.focus();
            await queryClient.invalidateQueries({ queryKey: signInProvidersQuery.queryKey });
            toast(t`Провайдера входу видалено`);
        },
        onError: (failure) => toast(describeError(failure, t`Не вдалося видалити провайдера. Спробуйте ще раз.`), { tone: "error" }),
    });

    /**
     * Asks and deletes the provider.
     */
    async function askToRemove(): Promise<void> {
        const confirmed = await confirm({
            title: t`Видалити провайдера «${name}»?`,
            text: t`Зв'язки з обліковими записами зникнуть. Хто активував обліковий запис через провайдера, не має пароля: скиньте його в картці користувача.`,
            confirmText: t`Видалити провайдера`,
            danger: true,
        });
        if (confirmed) {
            remove.mutate();
        }
    }

    return (
        <Card>
            <div className={layout.stack}>
                <div className={styles.head}>
                    <h2 className={styles.title}>{provider.name}</h2>
                    <Badge tone={provider.isEnabled ? "outline" : "neutral"}>{provider.isEnabled ? t`Увімкнено` : t`Вимкнено`}</Badge>
                </div>
                <DescriptionList
                    items={[
                        ...details,
                        [t`Домени електронної пошти`, provider.domains.join(", ")],
                        [t`Пов'язаних облікових записів`, formatNumber(provider.linkedAccounts)],
                        [t`Додано`, formatDate(provider.createdAt)],
                    ]}
                />
                <div className={layout.cluster}>
                    <Button variant="ghost" icon={Pencil} iconOnly onClick={onEdit}>
                        {t`Змінити провайдера «${name}»`}
                    </Button>
                    <Button variant="ghost" icon={Trash2} iconOnly busy={remove.isPending} onClick={() => void askToRemove()}>
                        {t`Видалити провайдера «${name}»`}
                    </Button>
                </div>
            </div>
        </Card>
    );
}
