import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { CircleAlert, IdCard, ShieldCheck } from "lucide-react";
import type { ProfileDto } from "@/shared/api/schema";
import { profileQuery } from "@/shared/session/profile";
import layout from "@/shared/styles/layout.module.css";
import { Badge } from "@/shared/ui/Badge";
import { ButtonLink } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { Skeleton, SkeletonGroup } from "@/shared/ui/Skeleton";
import styles from "./TaxNumberStatus.module.css";

/**
 * What the account's taxpayer number is: absent, entered but not bound by a signature, or confirmed.
 */
export type TaxNumberState = "missing" | "unconfirmed" | "confirmed";

/**
 * Reads the state of a taxpayer number.
 * @param profile The number and whether a signature bound it to the account.
 * @returns The state.
 */
export function taxNumberState(profile: Pick<ProfileDto, "taxNumber" | "taxNumberConfirmed">): TaxNumberState {
    if (!profile.taxNumber) {
        return "missing";
    }

    return profile.taxNumberConfirmed ? "confirmed" : "unconfirmed";
}

/**
 * The label of the state of a taxpayer number, the same wherever the number is shown.
 * @param props The props.
 * @param props.state The state.
 * @returns The label.
 */
export function TaxNumberBadge({ state }: { readonly state: TaxNumberState }) {
    const { t } = useLingui();
    switch (state) {
        case "confirmed":
            return (
                <Badge tone="success" icon={ShieldCheck}>
                    {t`Підтверджено`}
                </Badge>
            );
        case "unconfirmed":
            return (
                <Badge tone="warning" icon={CircleAlert}>
                    {t`Не підтверджено`}
                </Badge>
            );
        default:
            return (
                <Badge tone="danger" icon={CircleAlert}>
                    {t`Не вказано`}
                </Badge>
            );
    }
}

/**
 * Props of {@link TaxNumberStatus}.
 */
export interface TaxNumberStatusProps {
    /** What is signed: a document needs the number, local files only for a copy in the cabinet. */
    readonly target: "document" | "files";
}

/**
 * «РНОКПП» above the steps of the signing window: whether the number is entered and bound to the account, and what that
 * means for this signature — told before a file or a key is chosen, not after «Підписати». The number is masked but its
 * last digits: the window may be open in front of others.
 * @param props The props.
 * @returns The strip, or nothing when the profile cannot be read (its failure is a toast; the server still decides).
 */
export function TaxNumberStatus({ target }: TaxNumberStatusProps) {
    const { t } = useLingui();
    const { data: profile, isPending } = useQuery(profileQuery);

    if (isPending) {
        return (
            <SkeletonGroup className={styles.strip}>
                <Skeleton width="11rem" />
                <Skeleton width="80%" />
            </SkeletonGroup>
        );
    }

    if (!profile) {
        return null;
    }

    const state = taxNumberState(profile);
    const lastDigits = profile.taxNumber?.slice(-4) ?? "";
    const addressUnproven = state === "unconfirmed" && !profile.emailConfirmed;

    /**
     * What the state means for this signature and what to do about it.
     * @returns The text.
     */
    function explanation(): string {
        if (state === "confirmed") {
            return t`Підписуйте ключем, у сертифікаті якого записано цей номер: інший ключ кабінет не прийме.`;
        }

        if (state === "missing") {
            if (target === "document") {
                return t`Без нього підписати документ не можна.`;
            }

            return profile?.canEditTaxNumber
                ? t`Підписати файли можна й без нього, а зберегти копію в кабінеті — ні. Впишіть номер у профілі.`
                : t`Підписати файли можна й без нього, а зберегти копію в кабінеті — ні. Попросіть адміністратора внести номер у Вашу картку працівника.`;
        }

        if (addressUnproven) {
            return target === "document"
                ? t`Щоб підписати документ, номер треба підтвердити. Спершу підтвердьте електронну пошту в профілі.`
                : t`Підписати файли можна вже зараз. Щоб зберегти копію в кабінеті, спершу підтвердьте електронну пошту в профілі.`;
        }

        return target === "document"
            ? t`Перед підписом кабінет покаже коротку заяву. Підпишіть її тим самим ключем — це потрібно лише раз.`
            : t`Підписати файли можна вже зараз. Щоб зберегти копію в кабінеті, підпишіть коротку заяву тим самим ключем — лише раз.`;
    }

    return (
        <div className={styles.strip} data-state={state} role="group" aria-label={t`РНОКПП`}>
            <span className={styles.icon} aria-hidden="true">
                <Icon icon={IdCard} />
            </span>
            <div className={styles.body}>
                <p className={styles.heading}>
                    <span className={styles.name}>{t`РНОКПП`}</span>
                    {profile.taxNumber && (
                        <span className={styles.number}>
                            <span aria-hidden="true">•••• {lastDigits}</span>
                            <span className={layout.visuallyHidden}>{t`закінчується на ${lastDigits}`}</span>
                        </span>
                    )}
                    <TaxNumberBadge state={state} />
                </p>
                <p className={styles.text}>{explanation()}</p>
            </div>
            {(addressUnproven || (state === "missing" && profile.canEditTaxNumber)) && (
                <ButtonLink to="/profile" variant="secondary" size="sm" className={styles.action}>
                    {addressUnproven ? t`Підтвердити пошту` : t`Вказати РНОКПП`}
                </ButtonLink>
            )}
        </div>
    );
}
