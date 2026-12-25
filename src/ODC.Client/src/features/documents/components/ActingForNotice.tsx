import { useLingui } from "@lingui/react/macro";
import { UserCheck } from "lucide-react";
import type { ActingForDto } from "@/shared/api/schema";
import { Alert } from "@/shared/ui/Alert";

/**
 * Tells a substitute whose place they take on the route before they act.
 * @param props The props.
 * @param props.actingFor The absent participant with their role.
 * @returns The notice.
 */
export function ActingForNotice({ actingFor }: { readonly actingFor: ActingForDto }) {
    const { t } = useLingui();
    const { fullName } = actingFor.person;
    const texts = {
        Sign: t`Підписуйте власним ключем: у документі буде Ваш підпис із позначкою про заміщення.`,
        Seal: t`Накладайте печатку організації: у журналі буде записано Вас із позначкою про заміщення.`,
    };
    return (
        <Alert tone="outline" icon={UserCheck} title={t`Ви заміщуєте: ${fullName}`}>
            {actingFor.role === "Sign" || actingFor.role === "Seal"
                ? texts[actingFor.role]
                : t`Дію буде записано на Ваше ім'я з позначкою про заміщення.`}
        </Alert>
    );
}
