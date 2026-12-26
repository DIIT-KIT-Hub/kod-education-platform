import type { LucideIcon } from "lucide-react";
import type { ButtonHTMLAttributes, HTMLAttributes, PointerEvent, ReactNode, Ref } from "react";
import { Icon } from "./Icon";
import styles from "./TextInput.module.css";

/**
 * The class of the input inside an {@link InputShell}: no border and no background of its own.
 */
export const bareInput: string = styles.bare ?? "";

/**
 * Props of {@link InputShell}.
 */
export interface InputShellProps extends HTMLAttributes<HTMLDivElement> {
    /** The shell element (the anchor of a panel the field opens). */
    readonly ref?: Ref<HTMLDivElement>;
    /** The input, with the class {@link bareInput}. */
    readonly children: ReactNode;
    /** An icon before the text, which only shows what the field is for. */
    readonly leading?: LucideIcon;
    /** The buttons after the text ({@link ShellAction}). */
    readonly trailing?: ReactNode;
    /** The compact size of toolbars. */
    readonly compact?: boolean | undefined;
    /** Round ends, like a compact select beside it. */
    readonly pill?: boolean | undefined;
}

/**
 * The frame of a field that holds more than its text — an icon, a button that clears it, shows the password or opens a
 * calendar. The frame draws the border and shows the focus, the input and its extras stand in one row inside it, so an
 * extra never lies over the text and never leaves the field.
 * @param props The props.
 * @returns The field.
 */
export function InputShell({ children, leading, trailing, compact, pill, className, ...rest }: InputShellProps) {
    /**
     * A press on the frame itself (the icon, the room around the text) puts the cursor into the field.
     * @param event The pointer event.
     */
    function focusField(event: PointerEvent<HTMLDivElement>): void {
        if (event.target instanceof Element && !event.target.closest("input, button")) {
            event.preventDefault();
            event.currentTarget.querySelector("input")?.focus();
        }
    }

    return (
        <div
            {...rest}
            className={[styles.shell, compact && styles.compact, pill && styles.pill, className].filter(Boolean).join(" ")}
            data-leading={leading ? true : undefined}
            data-trailing={trailing ? true : undefined}
            onPointerDown={focusField}
        >
            {leading && (
                <span className={styles.slot}>
                    <Icon icon={leading} />
                </span>
            )}
            {children}
            {trailing}
        </div>
    );
}

/**
 * Props of {@link ShellAction}.
 */
export interface ShellActionProps extends Omit<ButtonHTMLAttributes<HTMLButtonElement>, "children" | "type"> {
    /** The button element. */
    readonly ref?: Ref<HTMLButtonElement>;
    /** The icon. */
    readonly icon: LucideIcon;
    /** The accessible name, also shown as the tooltip. */
    readonly label: string;
    /** A class of the icon (an animation of its change). */
    readonly iconClassName?: string | undefined;
}

/**
 * A round icon button inside an {@link InputShell}.
 * @param props The props.
 * @returns The button.
 */
export function ShellAction({ icon, label, iconClassName, className, ...rest }: ShellActionProps) {
    return (
        <button {...rest} type="button" className={[styles.action, className].filter(Boolean).join(" ")} aria-label={label} title={label}>
            <Icon icon={icon} className={iconClassName} />
        </button>
    );
}
