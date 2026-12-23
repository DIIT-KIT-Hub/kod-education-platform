import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { useState } from "react";
import { useNavigate } from "react-router";
import { useReveal } from "@/shared/lib/reveal";
import { ButtonLink } from "@/shared/ui/Button";
import { SkeletonText } from "@/shared/ui/Skeleton";
import { authApi } from "@/features/auth/api/authApi";
import { AuthHeader } from "@/features/auth/components/AuthHeader";
import { LinkAuthenticator, RecoveryCodes } from "@/features/auth/components/AuthenticatorEnrollment";
import { signInStepKeys, useRememberMe, useReturnUrl } from "@/features/auth/lib/flow";
import styles from "./auth.module.css";

/**
 * The sign-in of an account without an authenticator (an administrator reset it): the authenticator app is linked
 * and the recovery codes are shown once. New accounts link it inside the activation.
 * @returns The page.
 */
export function SetupAuthenticatorPage() {
    const { t } = useLingui();
    const navigate = useNavigate();
    const returnUrl = useReturnUrl();
    const rememberMe = useRememberMe();
    const [codes, setCodes] = useState<readonly string[] | null>(null);
    const pending = useQuery({
        queryKey: signInStepKeys.pending,
        queryFn: ({ signal }) => authApi.pending(signal),
        // Nothing is pending once the codes are shown, and the sign-in forgets every query.
        enabled: codes === null,
        retry: false,
        staleTime: Infinity,
        gcTime: 0,
    });
    const result = useReveal(codes);

    if (codes) {
        return (
            <div ref={result} className={styles.flow}>
                <RecoveryCodes
                    codes={codes}
                    continueText={t`Перейти до кабінету`}
                    onContinue={async () => {
                        await navigate(returnUrl, { replace: true });
                    }}
                />
            </div>
        );
    }

    if (pending.isPending) {
        return <SkeletonText lines={5} />;
    }

    if (pending.isError) {
        return (
            <>
                <AuthHeader title={t`Захистіть вхід`} pageTitle={t`Підключення автентифікатора`} />
                <ButtonLink to="/account/login" variant="secondary" icon={ArrowLeft}>
                    {t`До сторінки входу`}
                </ButtonLink>
            </>
        );
    }

    return <LinkAuthenticator rememberMe={rememberMe} onEnrolled={setCodes} />;
}
