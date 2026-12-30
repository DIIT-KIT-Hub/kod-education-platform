import { useLingui } from "@lingui/react/macro";
import { ImportWizard } from "@/shared/exchange/ImportWizard";
import layout from "@/shared/styles/layout.module.css";
import { Card } from "@/shared/ui/Card";
import { PageHeader } from "@/shared/ui/PageHeader";
import { importTemplateUrl } from "@/features/counterparties/api/counterpartiesApi";
import { DownloadButton } from "@/features/counterparties/components/DownloadButton";

/** The columns of the file; the server reads them by these names whatever the language of the interface. */
const importColumns = "Вид, Назва, Коротка назва, Код, Адреса, Контактна особа, Посада, E-mail, Телефон";

/** The words of the first column. */
const importKinds = "Юридична особа, ФОП, Фізична особа";

/**
 * Imports counterparties from a workbook: a check first, then the import of a file without errors.
 * @returns The page.
 */
export function CounterpartiesImportPage() {
    const { t } = useLingui();
    return (
        <>
            <PageHeader
                title={t`Імпорт контрагентів`}
                subtitle={t`Додавання й оновлення багатьох контрагентів з одного файлу XLSX.`}
                breadcrumbs={[{ text: t`Контрагенти`, to: "/counterparties" }, { text: t`Імпорт` }]}
            />
            <ImportWizard
                kind="documents.counterparties"
                accept=".xlsx"
                about={t`Рядки з однаковим кодом — це кілька контактних осіб одного контрагента.`}
                dropTitle={t`Перетягніть файл XLSX`}
                hint={t`До 5 МБ, до 5 000 рядків. Наявних контрагентів буде оновлено за кодом; порожня клітинка нічого не змінює.`}
                template={
                    <Card title={t`Шаблон`}>
                        <p className={[layout.textSm, layout.muted].join(" ")}>{t`Стовпці: ${importColumns}.`}</p>
                        <p className={[layout.textSm, layout.muted].join(" ")}>{t`Обов'язкові — вид і назва. Вид: ${importKinds}.`}</p>
                        <div className={layout.cluster}>
                            <DownloadButton url={importTemplateUrl()} fileName="counterparties-import-template.xlsx">
                                {t`Завантажити шаблон`}
                            </DownloadButton>
                        </div>
                    </Card>
                }
            />
        </>
    );
}
