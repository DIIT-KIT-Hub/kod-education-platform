import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import type { MessageDescriptor } from "@lingui/core";
import { useSearchParams } from "react-router";
import { Alert } from "@/shared/ui/Alert";

/** What each code of the server's answer means (`?sso=…`); anything else in the address says nothing. */
const refusals: ReadonlyMap<string, MessageDescriptor> = new Map([
    ["sso_failed", msg`Спробуйте ще раз або увійдіть із паролем. Якщо це повторюється, зверніться до адміністратора.`],
    ["sso_no_account", msg`Для Вашої адреси немає облікового запису в КОД. Його створює адміністратор Вашої організації.`],
    ["sso_unavailable", msg`Провайдер входу зараз не відповідає. Спробуйте пізніше або увійдіть із паролем.`],
]);

/**
 * Why the sign-in through a provider brought the person back to the sign-in page.
 * @returns The message, or nothing.
 */
export function SsoRefusal() {
    const { t } = useLingui();
    const [params] = useSearchParams();
    const refusal = refusals.get(params.get("sso") ?? "");
    return refusal ? (
        <Alert tone="danger" title={t`Не вдалося увійти через провайдера`}>
            {t(refusal)}
        </Alert>
    ) : null;
}
