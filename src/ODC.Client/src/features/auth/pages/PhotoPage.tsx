import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, Camera, LogOut } from "lucide-react";
import { useNavigate } from "react-router";
import { useCurrentUser } from "@/shared/session/session";
import { Button, ButtonLink } from "@/shared/ui/Button";
import { AuthHeader } from "@/features/auth/components/AuthHeader";
import { PhotoForm } from "@/features/auth/components/PhotoForm";
import { useReturnUrl } from "@/features/auth/lib/flow";
import { signOut } from "@/features/auth/lib/signOut";

/**
 * The profile photo: required before the cabinet can be used, and replaceable later.
 * @returns The page.
 */
export function PhotoPage() {
    const { t } = useLingui();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const returnUrl = useReturnUrl();
    const required = useCurrentUser().photoId === null;

    return (
        <>
            <AuthHeader
                icon={Camera}
                title={required ? t`Додайте фото профілю` : t`Фото профілю`}
                text={
                    required
                        ? t`Колеги бачать Ваше фото в документах, новинах і структурі. Без фото кабінетом користуватися не можна.`
                        : t`Нове фото замінить поточне всюди в кабінеті.`
                }
            />

            <PhotoForm
                onSaved={async () => {
                    await navigate(required ? returnUrl : "/profile", { replace: true });
                }}
            />

            {/* A user without a photo cannot go anywhere else. */}
            {required ? (
                <Button variant="ghost" icon={LogOut} block onClick={() => void signOut(queryClient, navigate)}>
                    {t`Вийти`}
                </Button>
            ) : (
                <ButtonLink to="/profile" variant="ghost" icon={ArrowLeft}>
                    {t`Повернутися`}
                </ButtonLink>
            )}
        </>
    );
}
