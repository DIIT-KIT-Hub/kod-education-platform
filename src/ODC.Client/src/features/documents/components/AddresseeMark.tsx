import { useLingui } from "@lingui/react/macro";
import { Icon } from "@/shared/ui/Icon";
import { addresseeIcons, addresseeKindNames, type AddresseeKind } from "@/features/documents/lib/addressees";
import styles from "./AddresseeMark.module.css";

/**
 * Props of {@link AddresseeMark}.
 */
export interface AddresseeMarkProps {
    /** A position or a group. */
    readonly kind: AddresseeKind;
    /** The size of the photos it stands among. */
    readonly size?: "sm" | "md";
}

/**
 * The picture of a position or a group where a person has a photo.
 * @param props The props.
 * @returns The picture, hidden from assistive technology: the name stands beside it.
 */
export function AddresseeMark({ kind, size = "sm" }: AddresseeMarkProps) {
    return (
        <span className={size === "md" ? `${styles.mark} ${styles.md}` : styles.mark} aria-hidden="true">
            <Icon icon={addresseeIcons[kind]} size="sm" />
        </span>
    );
}

/**
 * A position or a group in a list: its picture, its name and who acts for it.
 * @param props The props.
 * @param props.kind A position or a group.
 * @param props.name Its name.
 * @returns The line.
 */
export function AddresseeName({ kind, name }: { readonly kind: AddresseeKind; readonly name: string }) {
    const { t } = useLingui();
    return (
        <span className={styles.addressee}>
            <AddresseeMark kind={kind} />
            <span className={styles.text}>
                <span className={styles.name}>{name}</span>
                <span className={styles.meta}>{t(addresseeKindNames[kind])}</span>
            </span>
        </span>
    );
}
