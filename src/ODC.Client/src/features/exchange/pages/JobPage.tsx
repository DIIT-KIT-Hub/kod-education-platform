import { useLingui } from "@lingui/react/macro";
import { ArrowLeft, SearchX } from "lucide-react";
import { useParams } from "react-router";
import { isGone, isRefusal } from "@/shared/api/loadErrors";
import type { JobDto } from "@/shared/api/schema";
import { JobStateBadge } from "@/shared/exchange/JobStateBadge";
import { subjectOf } from "@/shared/exchange/jobs";
import { JobView } from "@/shared/exchange/JobView";
import { useJob } from "@/shared/exchange/useJob";
import { formatDateTime, formatFileSize } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DescriptionList } from "@/shared/ui/DescriptionList";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";
import { SkeletonPage } from "@/shared/ui/Skeleton";

/** How the formats of an exported file are called. */
const formatNames: Readonly<Record<string, string>> = { Xlsx: "Excel", Csv: "CSV", Pdf: "PDF", Zip: "ZIP" };

/**
 * One export or import: how far it came, its file or its report, and what the person can do next.
 * @returns The page.
 */
export function JobPage() {
    const { t, i18n } = useLingui();
    const { id = "" } = useParams();
    const { data: job, error, isPending } = useJob(id);
    if (isPending) {
        return <SkeletonPage />;
    }

    if (job === undefined || isGone(error)) {
        return <JobMissing error={error} />;
    }

    const subject = i18n._(subjectOf(job.kind).name);
    const title = job.fileName ?? subject;
    const list = job.direction === "Import" ? "/exchange?tab=import" : "/exchange";
    return (
        <>
            <PageHeader
                title={title}
                subtitle={job.direction === "Import" ? t`Імпорт: ${subject}` : t`Експорт: ${subject}`}
                breadcrumbs={[{ text: t`Файли та імпорт`, to: list }, { text: title }]}
            />
            <div className={layout.split}>
                <JobView key={job.id} job={job} />
                <Card title={t`Відомості`}>
                    <Facts job={job} />
                </Card>
            </div>
        </>
    );
}

/**
 * What is known of the job.
 * @param props The job.
 * @returns The list.
 */
function Facts({ job }: { readonly job: JobDto }) {
    const { t } = useLingui();
    const format = job.format !== null && Object.hasOwn(formatNames, job.format) ? formatNames[job.format] : job.format;
    return (
        <DescriptionList
            items={[
                [t`Статус`, <JobStateBadge key="state" job={job} />],
                [t`Формат`, format],
                [t`Розмір`, job.fileSize === null ? null : formatFileSize(job.fileSize)],
                [
                    job.direction === "Import" ? t({ message: "Передано", context: "job" }) : t({ message: "Замовлено", context: "job" }),
                    formatDateTime(job.createdAt),
                ],
                [t({ message: "Завершено", context: "job" }), job.finishedAt && formatDateTime(job.finishedAt)],
                [
                    t({ message: "Доступний до", context: "job" }),
                    job.expiresAt && job.state !== "Expired" ? formatDateTime(job.expiresAt) : null,
                ],
            ]}
        />
    );
}

/**
 * A job that cannot be shown: one that is not there is a state of the page, a failed load a toast.
 * @param props The error of the load.
 * @returns The page.
 */
function JobMissing({ error }: { readonly error: unknown }) {
    const { t } = useLingui();
    const title = t`Файли та імпорт`;
    return (
        <>
            <PageHeader title={title} />
            {isRefusal(error) && (
                <Card>
                    <EmptyState
                        icon={SearchX}
                        title={t`Запис не знайдено`}
                        text={t`Можливо, термін зберігання минув або посилання неправильне. Файли зберігаються недовго.`}
                    >
                        <ButtonLink to="/exchange" icon={ArrowLeft}>
                            {t`До файлів та імпорту`}
                        </ButtonLink>
                    </EmptyState>
                </Card>
            )}
        </>
    );
}
