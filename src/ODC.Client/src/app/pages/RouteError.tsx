import { useLingui } from "@lingui/react/macro";
import { House, LifeBuoy, Lock, RotateCw, TriangleAlert } from "lucide-react";
import { useEffect } from "react";
import { isRouteErrorResponse, useRouteError } from "react-router";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { DocumentTitle } from "@/shared/ui/DocumentTitle";
import { EmptyState } from "@/shared/ui/EmptyState";

/**
 * Shown when a page is forbidden (403 from a permission guard) or fails to load or render (e.g. the server cannot be
 * reached).
 * @returns The error view.
 */
export function RouteError() {
    const { t } = useLingui();
    const error = useRouteError();

    const forbidden = isRouteErrorResponse(error) && error.status === 403;

    useEffect(() => {
        if (!forbidden) {
            console.error(error);
        }
    }, [error, forbidden]);

    if (forbidden) {
        return (
            <>
                <DocumentTitle>{t`Доступ обмежено`}</DocumentTitle>
                <Card>
                    <EmptyState
                        icon={Lock}
                        page
                        title={t`У Вас немає доступу до цього розділу`}
                        text={t`Якщо він потрібен для роботи, створіть звернення — його розгляне служба підтримки кабінету.`}
                    >
                        <ButtonLink to="/" icon={House}>
                            {t`На головну`}
                        </ButtonLink>
                        <ButtonLink to="/requests/new" variant="secondary" icon={LifeBuoy}>
                            {t`Створити звернення`}
                        </ButtonLink>
                    </EmptyState>
                </Card>
            </>
        );
    }

    return (
        <>
            <DocumentTitle>{t`Не вдалося завантажити сторінку`}</DocumentTitle>
            <EmptyState icon={TriangleAlert} page title={t`Не вдалося завантажити сторінку`} text={t`Оновіть її або спробуйте пізніше.`}>
                <Button icon={RotateCw} onClick={() => window.location.reload()}>
                    {t`Оновити`}
                </Button>
                <ButtonLink to="/" variant="secondary" icon={House}>
                    {t`На головну`}
                </ButtonLink>
            </EmptyState>
        </>
    );
}
