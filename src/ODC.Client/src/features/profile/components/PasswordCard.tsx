import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { KeyRound } from "lucide-react";
import { insideQuotes } from "@/shared/lib/quotes";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { signInLinksQuery } from "@/features/profile/api/profileApi";

/**
 * The person's password: where it is changed. Whoever signs in with a directory changes it there; an administrator of the
 * platform always has the cabinet's own.
 * @returns The card.
 */
export function PasswordCard() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const links = useQuery(signInLinksQuery);
    const directory = links.data?.find((link) => link.isDirectory);
    if (directory && !hasPermission(user, Permissions.administrationAll)) {
        const name = insideQuotes(directory.name);
        return (
            <Card
                title={t`Пароль`}
                subtitle={t`Ви входите з паролем каталогу «${name}». Змініть або відновіть його у своїй організації, а не в КОД.`}
            />
        );
    }

    return (
        <Card title={t`Пароль`} subtitle={t`Не використовуйте його в інших сервісах. Змініть пароль, якщо його міг дізнатися хтось інший.`}>
            <div>
                <ButtonLink to="/account/change-password" icon={KeyRound}>
                    {t`Змінити пароль`}
                </ButtonLink>
            </div>
        </Card>
    );
}
