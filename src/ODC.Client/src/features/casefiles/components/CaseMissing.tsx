import { useLingui } from "@lingui/react/macro";
import { ArrowLeft, FolderArchive } from "lucide-react";
import { isRefusal } from "@/shared/api/loadErrors";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";

/**
 * Props of {@link CaseMissing}.
 */
export interface CaseMissingProps {
    /** Why it was not read. */
    readonly error: unknown;
    /** Whether an act of destruction was asked for instead of a case. */
    readonly act?: boolean;
}

/**
 * The page of a case or an act that cannot be shown: one that is not there is a state of the page, a failed load a toast.
 * @param props The props.
 * @returns The page.
 */
export function CaseMissing({ error, act = false }: CaseMissingProps) {
    const { t } = useLingui();
    const title = act ? t`Акт про знищення` : t`Справа`;
    return (
        <>
            <PageHeader title={title} breadcrumbs={[{ text: t`Справи`, to: "/case-files" }, { text: title }]} />
            {isRefusal(error) && (
                <Card>
                    <EmptyState
                        icon={FolderArchive}
                        title={act ? t`Акт не знайдено` : t`Справу не знайдено`}
                        text={t`Можливо, посилання неправильне або Ви не маєте доступу.`}
                    >
                        <ButtonLink to={act ? "/case-files/acts" : "/case-files"} icon={ArrowLeft}>
                            {act ? t`До актів` : t`До номенклатури`}
                        </ButtonLink>
                    </EmptyState>
                </Card>
            )}
        </>
    );
}
