import { useLingui } from "@lingui/react/macro";
import { apiUrl } from "@/shared/api/organization";
import { useQuery } from "@tanstack/react-query";
import { ArrowRight, CircleCheck, FileSpreadsheet, IdCard, ListChecks, MailCheck, Table, Upload, UserCog, UserPlus } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ImportRowErrorDto, SpreadsheetFormat, UserImportReportDto } from "@/shared/api/schema";
import { formatNumber } from "@/shared/i18n/format";
import { downloadFile } from "@/shared/lib/download";
import { useReveal } from "@/shared/lib/reveal";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DataGrid, type ListColumn } from "@/shared/ui/DataGrid";
import { Disclosure } from "@/shared/ui/Disclosure";
import { FileDrop } from "@/shared/ui/FileDrop";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Progress } from "@/shared/ui/Progress";
import { StatCard } from "@/shared/ui/StatCard";
import { toast } from "@/shared/ui/Toast";
import { adminApi, importRolesQuery } from "@/features/admin/api/adminApi";
import { DownloadButton, type DownloadMessages } from "@/features/admin/components/DownloadButton";
import { PagedItems } from "@/shared/ui/PagedItems";
import { UserExportButtons } from "@/features/admin/components/UserExportButtons";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import styles from "./admin.module.css";

/** The largest import file (matches FileRules.MaxImportSize). */
const maxImportBytes = 5 * 1024 * 1024;

/** The columns of the import file (the template has the same headers). */
const importColumns = "Email, Прізвище, Ім'я, По батькові, Телефон, Код підрозділу, Код ролі, Посада, Статус, РНОКПП";

/** The formats of the template, in the order of the buttons. */
const templateFormats: readonly SpreadsheetFormat[] = ["Xlsx", "Csv"];

/**
 * Bulk creation and update of accounts from XLSX or CSV (checked first, applied only without errors) and the export.
 * @returns The page.
 */
export function UsersImportPage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const hub = useAdminCrumbs();
    const canView = hasPermission(user, Permissions.usersView);
    const canImport = hasPermission(user, Permissions.usersImport);
    const canExport = hasPermission(user, Permissions.usersExport);
    const roles = useQuery({ ...importRolesQuery, enabled: canImport });
    const [file, setFile] = useState<File | null>(null);
    const [report, setReport] = useState<UserImportReportDto | null>(null);
    const [busy, setBusy] = useState(false);
    const [params, setParams] = useViewParams();
    const result = useReveal(report);
    // The next step after a check without errors is the import, so the check gives up the main button.
    const ready = report !== null && !report.applied && report.errors.length === 0;
    const templateMessages: DownloadMessages = {
        started: t`Шаблон готується до завантаження.`,
        done: (fileName) => t`Шаблон ${fileName} завантажено.`,
        failed: t`Не вдалося завантажити шаблон. Спробуйте ще раз.`,
    };

    /**
     * Checks the file (dry run) or applies it; toasts say when it started and how it ended.
     * @param dryRun Whether only to check.
     */
    async function run(dryRun: boolean): Promise<void> {
        if (!file) {
            return;
        }

        setBusy(true);
        toast(dryRun ? t`Перевірку файлу розпочато.` : t`Імпорт користувачів розпочато. Це може тривати кілька хвилин.`, {
            tone: "info",
        });
        try {
            const answer = await adminApi.importUsers(file, dryRun);
            setReport(answer);
            // The errors of another file start from their first page.
            if (params.has("errors")) {
                const next = new URLSearchParams(params);
                next.delete("errors");
                setParams(next, { replace: true });
            }

            const errors = answer.errors.length;
            if (errors > 0) {
                toast(dryRun ? t`Перевірку завершено. Знайдено помилок: ${errors}.` : t`Імпорт не виконано. Знайдено помилок: ${errors}.`, {
                    tone: "warning",
                });
            } else if (dryRun) {
                toast(t`Перевірку завершено: помилок не знайдено.`);
            } else {
                toast(t`Імпорт завершено. Створено: ${answer.usersToCreate}, оновлено: ${answer.usersToUpdate}.`);
            }
        } catch (failure) {
            setReport(null);
            toast(describeError(failure, t`Не вдалося обробити файл. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <>
            <PageHeader
                title={t`Імпорт і експорт користувачів`}
                subtitle={t`Масове створення та оновлення облікових записів із файлів XLSX або CSV.`}
                breadcrumbs={[...hub, { text: t`Користувачі`, to: canView ? "/admin/users" : undefined }, { text: t`Імпорт і експорт` }]}
            />

            <div className={layout.split}>
                <div className={layout.stackLg}>
                    {canImport && (
                        <>
                            <Card
                                title={t`1. Оберіть файл`}
                                subtitle={t`Рядки з однаковою електронною поштою — це кілька посад одного користувача.`}
                            >
                                <FileDrop
                                    icon={FileSpreadsheet}
                                    accept=".xlsx,.csv"
                                    disabled={busy}
                                    title={file?.name ?? t`Перетягніть файл XLSX або CSV`}
                                    hint={t`До 5 МБ, до 10 000 рядків. Наявні облікові записи оновлюються за електронною поштою. Посади — лише в підрозділах організацій, якими Ви керуєте.`}
                                    onFiles={(files) => {
                                        const chosen = files[0] ?? null;
                                        setReport(null);
                                        if (chosen && chosen.size > maxImportBytes) {
                                            setFile(null);
                                            toast(t`Файл імпорту не може бути більшим за 5 МБ.`, { tone: "warning" });
                                            return;
                                        }

                                        setFile(chosen);
                                    }}
                                />
                                <div className={layout.cluster}>
                                    <Button
                                        variant={ready ? "secondary" : "primary"}
                                        icon={ListChecks}
                                        disabled={!file}
                                        busy={busy}
                                        onClick={() => void run(true)}
                                    >
                                        {t({ message: "Перевірити", context: "import" })}
                                    </Button>
                                </div>
                            </Card>

                            {busy && <Progress />}
                            {report && (
                                <div ref={result}>
                                    <ImportReport report={report} busy={busy} onImport={() => void run(false)} />
                                </div>
                            )}
                        </>
                    )}
                </div>

                <div className={layout.stackLg}>
                    {canImport && (
                        <Card title={t`Шаблон`}>
                            <p className={[layout.textSm, layout.muted].join(" ")}>{t`Стовпці: ${importColumns}.`}</p>
                            <div className={layout.cluster}>
                                {templateFormats.map((format) => (
                                    <DownloadButton
                                        key={format}
                                        download={(fileName) =>
                                            downloadFile(apiUrl(`/api/v1/user-imports/template?format=${format}`), fileName)
                                        }
                                        fileName={`users-import-template.${format.toLowerCase()}`}
                                        messages={templateMessages}
                                        variant="secondary"
                                        size="sm"
                                    >
                                        {format.toUpperCase()}
                                    </DownloadButton>
                                ))}
                            </div>
                            {roles.data && roles.data.length > 0 && (
                                <Disclosure icon={IdCard} title={t`Коди ролей`} count={roles.data.length}>
                                    <PagedItems bare items={roles.data}>
                                        {(shown) => (
                                            <dl className={styles.codes}>
                                                {shown.map((role) => (
                                                    <div key={role.id}>
                                                        <dt>{role.code}</dt>
                                                        <dd>{role.name}</dd>
                                                    </div>
                                                ))}
                                            </dl>
                                        )}
                                    </PagedItems>
                                </Disclosure>
                            )}
                        </Card>
                    )}
                    {canExport && (
                        <Card title={t`Експорт`}>
                            <p className={[layout.textSm, layout.muted].join(" ")}>
                                {t`Експортує всіх користувачів у форматі, який приймає імпорт (без паролів).`}
                            </p>
                            <div className={layout.cluster}>
                                <UserExportButtons size="sm" />
                            </div>
                        </Card>
                    )}
                </div>
            </div>
        </>
    );
}

/**
 * Props of {@link ImportReport}.
 */
interface ImportReportProps {
    /** The report. */
    readonly report: UserImportReportDto;
    /** Whether a check or an import is under way. */
    readonly busy: boolean;
    /** Imports the checked file. */
    readonly onImport: () => void;
}

/**
 * The result of a check or an import: counts, errors by row (paged), how many new accounts got the invitation, how many
 * accounts that still await activation were unblocked (told apart from the new ones, and named also when the cabinet
 * sends no e-mail: review R1-B03), and the next step: the import of a file without errors, then the users.
 * @param props The props.
 * @returns The card.
 */
function ImportReport({ report, busy, onImport }: ImportReportProps) {
    const { t } = useLingui();
    const canView = hasPermission(useCurrentUser(), Permissions.usersView);

    const columns: ListColumn<ImportRowErrorDto>[] = [
        { key: "row", title: t`Рядок`, sortValue: (item) => item.row, primary: true, numeric: true, render: (item) => item.row },
        { key: "email", title: t`Електронна пошта`, sortValue: (item) => item.email, render: (item) => item.email },
        { key: "message", title: t`Помилка`, sortValue: (item) => item.message, width: 40, render: (item) => item.message },
    ];

    return (
        <Card title={report.applied ? t`2. Імпорт виконано` : t`2. Результат перевірки`}>
            <div className={[layout.colsStats, layout.stagger].join(" ")}>
                <StatCard label={t`Рядків у файлі`} value={formatNumber(report.totalRows)} icon={Table} />
                <StatCard
                    label={report.applied ? t`Створено` : t`Буде створено`}
                    value={formatNumber(report.usersToCreate)}
                    icon={UserPlus}
                    inverse={report.applied}
                />
                <StatCard
                    label={report.applied ? t`Оновлено` : t`Буде оновлено`}
                    value={formatNumber(report.usersToUpdate)}
                    icon={UserCog}
                />
            </div>

            {report.errors.length > 0 ? (
                <>
                    <Alert tone="danger" title={t`Знайдено помилок: ${report.errors.length}`}>
                        {t`Виправте файл і перевірте його ще раз — імпорт можливий лише без помилок.`}
                    </Alert>
                    <DataGrid
                        columns={columns}
                        rows={report.errors}
                        pageParam="errors"
                        rowKey={(item) => `${item.row}:${item.email}:${item.message}`}
                        caption={t`Помилки імпорту`}
                        emptyIcon={CircleCheck}
                        emptyTitle={t`Помилок не знайдено`}
                    />
                </>
            ) : (
                !report.applied && (
                    <>
                        <Alert tone="outline" icon={CircleCheck}>
                            {t`Помилок не знайдено.`}
                        </Alert>
                        <div className={layout.cluster}>
                            <Button icon={Upload} busy={busy} onClick={onImport}>
                                {t`Імпортувати`}
                            </Button>
                        </div>
                    </>
                )
            )}

            {report.applied && report.usersToCreate > 0 && (
                <Alert tone="outline" icon={MailCheck}>
                    {report.emailConfigured
                        ? t`Нових облікових записів: ${report.usersToCreate}. Запрошення надіслано: ${report.invitationsSent}. Користувачі активують облікові записи самі — паролі ніхто не передає.`
                        : t`Нових облікових записів: ${report.usersToCreate}. Надсилання листів не налаштовано: повідомте користувачів, що їм потрібно активувати обліковий запис на сторінці входу.`}
                </Alert>
            )}
            {report.applied && report.activationCalls > 0 && (
                <Alert tone="outline" icon={MailCheck}>
                    {report.emailConfigured
                        ? t`Розблоковано тих, хто ще не активував обліковий запис: ${report.activationCalls}. Їм надіслано лист із закликом активувати обліковий запис.`
                        : t`Розблоковано тих, хто ще не активував обліковий запис: ${report.activationCalls}. Надсилання листів не налаштовано: повідомте їх, що обліковий запис потрібно активувати на сторінці входу.`}
                </Alert>
            )}
            {report.applied && canView && (
                <div className={layout.cluster}>
                    <ButtonLink to="/admin/users" variant="secondary" iconEnd={ArrowRight}>
                        {t`До користувачів`}
                    </ButtonLink>
                </div>
            )}
        </Card>
    );
}
