import { useLingui } from "@lingui/react/macro";
import { ArrowLeft, BriefcaseBusiness } from "lucide-react";
import { isRefusal } from "@/shared/api/loadErrors";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { PageHeader } from "@/shared/ui/PageHeader";

/**
 * The page of a deal that is not there for the person: it does not exist, they are not in it, or a guest's deal is in the
 * archive. Another failure is a toast.
 * @param props The failure of the query.
 * @returns The page.
 */
export function DealMissing({ error }: { readonly error: unknown }) {
    const { t } = useLingui();
    return (
        <>
            <PageHeader title={t`Угода`} breadcrumbs={[{ text: t`Угоди`, to: "/deals" }, { text: t`Угода` }]} />
            {isRefusal(error) && (
                <Card>
                    <EmptyState
                        icon={BriefcaseBusiness}
                        title={t`Угоду не знайдено`}
                        text={t`Можливо, посилання неправильне, Вас вилучили з угоди або її перенесли до архіву.`}
                    >
                        <ButtonLink to="/deals" icon={ArrowLeft}>
                            {t`До угод`}
                        </ButtonLink>
                    </EmptyState>
                </Card>
            )}
        </>
    );
}
