import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Building2 } from "lucide-react";
import { useEffect, useState } from "react";
import { describeError } from "@/shared/api/problem";
import { insideQuotes } from "@/shared/lib/quotes";
import { Button } from "@/shared/ui/Button";
import { toast } from "@/shared/ui/Toast";
import { authApi, ssoProvidersQuery } from "@/features/auth/api/authApi";

/**
 * Props of {@link SsoButtons}.
 */
export interface SsoButtonsProps {
    /** The page the person wanted. */
    readonly returnUrl: string;
    /** Tells whether they asked to stay signed in, when a button is pressed. */
    readonly rememberMe: () => boolean;
    /** Whether another way of signing in is under way. */
    readonly disabled: boolean;
}

/**
 * The buttons of the organizations' own sign-in providers; nothing when the cabinet has none. The provider's page opens in
 * this tab and leads back to the step of the authenticator.
 * @param props The props.
 * @returns The buttons.
 */
export function SsoButtons({ returnUrl, rememberMe, disabled }: SsoButtonsProps) {
    const { t } = useLingui();
    const providers = useQuery(ssoProvidersQuery);
    const [chosen, setChosen] = useState<string | null>(null);

    // The page may come back from the browser's cache as it was left: with a button that still waits.
    useEffect(() => {
        const release = () => setChosen(null);
        window.addEventListener("pageshow", release);
        return () => window.removeEventListener("pageshow", release);
    }, []);

    /**
     * Asks the server for the address of the provider and goes there.
     * @param id The provider.
     */
    async function start(id: string): Promise<void> {
        setChosen(id);
        try {
            const { authorizationUrl } = await authApi.startSso(id, returnUrl, rememberMe());
            window.location.assign(authorizationUrl);
        } catch (failure) {
            setChosen(null);
            toast(describeError(failure, t`Не вдалося відкрити сторінку провайдера. Спробуйте ще раз або увійдіть із паролем.`), {
                tone: "error",
            });
        }
    }

    return (providers.data ?? []).map((provider) => {
        const name = insideQuotes(provider.name);
        return (
            <Button
                key={provider.id}
                variant="secondary"
                size="lg"
                block
                icon={Building2}
                busy={chosen === provider.id}
                disabled={disabled || chosen !== null}
                onClick={() => void start(provider.id)}
            >
                {t`Увійти через «${name}»`}
            </Button>
        );
    });
}
