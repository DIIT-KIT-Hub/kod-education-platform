import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { IdCard } from "lucide-react";
import { apiUrl } from "@/shared/api/organization";
import type { SpreadsheetFormat } from "@/shared/api/schema";
import { ExportButton } from "@/shared/exchange/ExportButton";
import { ImportWizard } from "@/shared/exchange/ImportWizard";
import { downloadFile } from "@/shared/lib/download";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { useAdminCrumbs } from "@/shared/session/useAdminCrumbs";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { Disclosure } from "@/shared/ui/Disclosure";
import { PagedItems } from "@/shared/ui/PagedItems";
import { PageHeader } from "@/shared/ui/PageHeader";
import { exportUsers, importRolesQuery } from "@/features/admin/api/adminApi";
import { DownloadButton, type DownloadMessages } from "@/features/admin/components/DownloadButton";
import styles from "./admin.module.css";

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

    return (
        <>
            <PageHeader
                title={t`Імпорт і експорт користувачів`}
                subtitle={t`Масове створення та оновлення облікових записів із файлів XLSX або CSV.`}
                breadcrumbs={[...hub, { text: t`Користувачі`, to: canView ? "/admin/users" : undefined }, { text: t`Імпорт і експорт` }]}
            />
            {canImport ? (
                <ImportWizard
                    kind="people.users"
                    accept=".xlsx,.csv"
                    about={t`Рядки з однаковою електронною поштою — це кілька посад одного користувача.`}
                    dropTitle={t`Перетягніть файл XLSX або CSV`}
                    hint={t`До 5 МБ, до 10 000 рядків. Наявні облікові записи оновлюються за електронною поштою. Посади — лише в підрозділах організацій, якими Ви керуєте.`}
                    template={
                        <div className={layout.stackLg}>
                            <TemplateCard />
                            {canExport && <ExportCard />}
                        </div>
                    }
                />
            ) : (
                canExport && <ExportCard />
            )}
        </>
    );
}

/**
 * The template of the import: its columns, the files to fill in and the codes of the roles.
 * @returns The card.
 */
function TemplateCard() {
    const { t } = useLingui();
    const roles = useQuery(importRolesQuery);
    const messages: DownloadMessages = {
        started: t`Шаблон готується до завантаження.`,
        done: (fileName) => t`Шаблон ${fileName} завантажено.`,
        failed: t`Не вдалося завантажити шаблон. Спробуйте ще раз.`,
    };

    return (
        <Card title={t`Шаблон`}>
            <p className={[layout.textSm, layout.muted].join(" ")}>{t`Стовпці: ${importColumns}.`}</p>
            <div className={layout.cluster}>
                {templateFormats.map((format) => (
                    <DownloadButton
                        key={format}
                        download={(fileName) => downloadFile(apiUrl(`/api/v1/user-imports/template?format=${format}`), fileName)}
                        fileName={`users-import-template.${format.toLowerCase()}`}
                        messages={messages}
                        variant="secondary"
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
    );
}

/**
 * The export of every user, whose workbook the import takes back.
 * @returns The card.
 */
function ExportCard() {
    const { t } = useLingui();
    return (
        <Card title={t`Експорт`}>
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {t`Експортує всіх користувачів без паролів. Файли Excel і CSV можна змінити й імпортувати назад.`}
            </p>
            <div className={layout.cluster}>
                <ExportButton run={(format) => exportUsers(undefined, format)} />
            </div>
        </Card>
    );
}
