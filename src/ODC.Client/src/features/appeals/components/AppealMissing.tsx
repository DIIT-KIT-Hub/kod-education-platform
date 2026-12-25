import { useLingui } from "@lingui/react/macro";
import { ArrowLeft, Mailbox } from "lucide-react";
import { isRefusal } from "@/shared/api/loadErrors";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";

/**
 * An appeal that cannot be shown: one that is not there is a state of the page, a failed load a toast.
 * @param props The error of the load.
 * @returns The page.
 */
export function AppealMissing({ error }: { readonly error: unknown }) {
    const { t } = useLingui();
    const title = t`Звернення громадянина`;
    return (
        <>
            <PageHeader title={title} breadcrumbs={[{ text: t`Звернення громадян`, to: "/appeals" }, { text: title }]} />
            {isRefusal(error) && (
                <Card>
                    <EmptyState
                        icon={Mailbox}
                        title={t({ message: "Звернення не знайдено", context: "appeal" })}
                        text={t`Можливо, посилання неправильне або Ви не маєте доступу.`}
                    >
                        <ButtonLink to="/appeals" icon={ArrowLeft}>
                            {t`До звернень громадян`}
                        </ButtonLink>
                    </EmptyState>
                </Card>
            )}
        </>
    );
}
