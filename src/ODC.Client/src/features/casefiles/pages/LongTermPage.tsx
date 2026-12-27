import { useLingui } from "@lingui/react/macro";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { CircleCheck, ShieldCheck } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { IntegrityItemDto } from "@/shared/api/schema";
import { integrityFailureNames } from "@/shared/i18n/display";
import { formatDay } from "@/shared/i18n/format";
import { readGridView } from "@/shared/lib/gridView";
import { useViewParams } from "@/shared/lib/viewParams";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Badge } from "@/shared/ui/Badge";
import { Button } from "@/shared/ui/Button";
import { DataGrid, GridPrimary, type GridColumn } from "@/shared/ui/DataGrid";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Select } from "@/shared/ui/Select";
import { SkeletonTable } from "@/shared/ui/Skeleton";
import { toast } from "@/shared/ui/Toast";
import { acknowledgeIntegrityFailure, documentIntegrityQuery, integrityKey } from "@/features/casefiles/api/documentIntegrityApi";
import { CaseSections } from "@/features/casefiles/components/CaseSections";

/** How far ahead the report may look, in months. */
const horizons: readonly number[] = [6, 12, 24, 36, 60];

/** How far ahead the report looks at first, in months. */
const defaultHorizon = 12;

/**
 * Long-term keeping: the documents of the cases whose signatures can soon no longer be verified, and the files the regular
 * check found damaged.
 * @returns The page.
 */
export function LongTermPage() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [params, setParams] = useViewParams();
    const [running, setRunning] = useState<string | null>(null);
    const damaged = params.get("view") === "damaged";
    const months = horizons.find((item) => item === Number(params.get("months"))) ?? defaultHorizon;
    const report = useQuery(documentIntegrityQuery(damaged ? undefined : months, readGridView(params)));
    const days = report.data?.intervalDays;

    /**
     * Changes what the report shows and returns to its first page. The two reports have different columns, so the order of one
     * is not kept for the other.
     * @param key The parameter.
     * @param value The value.
     */
    function choose(key: string, value: string): void {
        const next = new URLSearchParams(params);
        next.set(key, value);
        next.delete("page");
        if (key === "view") {
            next.delete("sortBy");
            next.delete("descending");
        }

        setParams(next, { replace: true });
    }

    /**
     * Records that the person knows of a damaged file.
     * @param item The document.
     */
    async function acknowledge(item: IntegrityItemDto): Promise<void> {
        setRunning(item.documentId);
        try {
            await acknowledgeIntegrityFailure(item.documentId);
            toast(t`Пошкодження взято до відома`);
            await queryClient.invalidateQueries({ queryKey: integrityKey });
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зберегти позначку. Спробуйте ще раз.`), { tone: "error" });
        } finally {
            setRunning(null);
        }
    }

    const columns: GridColumn<IntegrityItemDto>[] = [
        {
            key: "title",
            title: t`Документ`,
            sortKey: "title",
            primary: true,
            render: (item) =>
                item.title === null ? (
                    <span className={layout.muted}>{t`Ви не маєте доступу до цього документа`}</span>
                ) : (
                    <GridPrimary to={`/documents/${item.documentId}`}>{item.title}</GridPrimary>
                ),
        },
        { key: "number", title: t`Номер`, sortKey: "number", numeric: true, render: (item) => item.registrationNumber },
        {
            key: "case",
            title: t`Справа`,
            sortKey: "case",
            render: (item) => `${item.caseFile.index} (${item.caseFile.year})`,
        },
        ...(damaged
            ? [
                  {
                      key: "failure",
                      title: t`Що сталося`,
                      sortKey: "failure",
                      render: (item: IntegrityItemDto) =>
                          item.failure && <Badge tone="danger">{t(integrityFailureNames[item.failure])}</Badge>,
                  },
                  {
                      key: "failed",
                      title: t`Виявлено`,
                      sortKey: "failed",
                      render: (item: IntegrityItemDto) => formatDay(item.failedAt),
                  },
                  {
                      key: "actions",
                      title: t`Дії`,
                      actions: true as const,
                      render: (item: IntegrityItemDto) =>
                          item.acknowledgedAt ? (
                              <Badge tone="dashed">{t`Взято до відома`}</Badge>
                          ) : (
                              <Button
                                  variant="secondary"
                                  size="sm"
                                  icon={CircleCheck}
                                  busy={running === item.documentId}
                                  disabled={running !== null}
                                  onClick={() => void acknowledge(item)}
                              >
                                  {t`Взяти до відома`}
                              </Button>
                          ),
                  },
              ]
            : [
                  {
                      key: "until",
                      title: t`Підписи можна перевірити до`,
                      sortKey: "until",
                      render: (item: IntegrityItemDto) => formatDay(item.verifiableUntil),
                  },
                  {
                      key: "checked",
                      title: t`Файли перевірено`,
                      sortKey: "checked",
                      render: (item: IntegrityItemDto) => formatDay(item.checkedAt),
                  },
              ]),
    ];

    return (
        <>
            <PageHeader
                width="wide"
                title={t`Тривале зберігання`}
                subtitle={t`Чи цілі файли документів у справах і доки можна перевірити їхні підписи.`}
                breadcrumbs={[{ text: t`Справи`, to: "/case-files" }, { text: t`Тривале зберігання` }]}
            />
            <CaseSections current="long-term" />
            {/* Both choices always have a value: they say what the report is of and narrow nothing, so there is nothing to reset. */}
            <FilterBar
                quick={
                    <>
                        <Select
                            compact
                            aria-label={t`Що показати`}
                            value={damaged ? "damaged" : "signatures"}
                            onChange={(value) => choose("view", value)}
                            options={[
                                { value: "signatures", label: t`Строки підписів` },
                                { value: "damaged", label: t`Пошкоджені файли` },
                            ]}
                        />
                        {!damaged && (
                            <Select
                                compact
                                aria-label={t`На скільки місяців наперед`}
                                value={String(months)}
                                onChange={(value) => choose("months", value)}
                                options={horizons.map((item) => ({ value: String(item), label: t`${item} міс. наперед` }))}
                            />
                        )}
                    </>
                }
            />
            <div className={layout.stack}>
                {report.data && !report.data.isEnabled && (
                    <Alert title={t`Регулярну перевірку файлів вимкнено`}>
                        {t`Кабінет не перевіряє, чи не змінилися файли справ. Увімкнути перевірку може адміністратор сервера.`}
                    </Alert>
                )}
                {report.data?.isEnabled && (
                    <p
                        className={layout.muted}
                    >{t`Кабінет перечитує кожен файл справ приблизно раз на ${days} дн. і порівнює його з контрольною сумою.`}</p>
                )}
                {!damaged && (
                    <p className={layout.muted}>
                        {t`Документи, підписи яких протягом вибраного часу може стати неможливо перевірити. Дату оцінено за сертифікатами й позначками часу. Кабінет поки що не поновлює позначки часу сам.`}
                    </p>
                )}
                {report.isPending && <SkeletonTable rows={6} columns={4} />}
                {report.data && (
                    <DataGrid
                        columns={columns}
                        result={report.data.documents}
                        rowKey={(item) => item.documentId}
                        caption={damaged ? t`Пошкоджені файли` : t`Строки підписів`}
                        emptyIcon={ShieldCheck}
                        emptyTitle={damaged ? t`Пошкоджених файлів не виявлено` : t`Таких документів немає`}
                        emptyText={
                            damaged
                                ? t`Тут з'являться документи справ, файли яких не вдалося прочитати або які змінилися.`
                                : t`Оберіть довший час, щоб побачити документи з пізнішим строком.`
                        }
                    />
                )}
            </div>
        </>
    );
}
