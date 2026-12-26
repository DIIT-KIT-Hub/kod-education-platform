import { useLingui } from "@lingui/react/macro";
import { X } from "lucide-react";
import { useEffect, useId, useLayoutEffect, useRef, type ReactNode } from "react";
import { Button } from "./Button";
import styles from "./Dialog.module.css";
import { modalsChanged } from "./Toast";

/**
 * Props of {@link Dialog}.
 */
export interface DialogProps {
    /** Whether the dialog is shown. */
    readonly open: boolean;
    /** Called when the user closes it (Escape, the close button, the backdrop). */
    readonly onClose: () => void;
    /** The title. */
    readonly title: ReactNode;
    /** The content. */
    readonly children?: ReactNode;
    /** The buttons at the bottom. */
    readonly actions?: ReactNode;
    /** A wider dialog (forms, previews). */
    readonly wide?: boolean;
    /** As large as the screen allows, its content filling the height (reading a file). */
    readonly full?: boolean;
    /** A line under the title. */
    readonly description?: ReactNode;
    /** Keeps the dialog open while an action runs (Escape, the backdrop and the close button do nothing). */
    readonly locked?: boolean;
}

/**
 * A modal dialog built on the native dialog element (focus trap, Escape and the top layer come from the browser). The
 * focus starts on the element marked with `data-initial-focus`, else on the first one.
 * @param props The props.
 * @returns The dialog.
 */
export function Dialog({ open, onClose, title, children, actions, wide, full, description, locked }: DialogProps) {
    const { t } = useLingui();
    const ref = useRef<HTMLDialogElement>(null);
    const pressedOnBackdrop = useRef(false);
    const titleId = useId();
    const descriptionId = useId();

    /**
     * Closes the dialog unless it is locked.
     */
    function close(): void {
        if (!locked) {
            onClose();
        }
    }

    useEffect(() => {
        const dialog = ref.current;
        if (!dialog) {
            return;
        }

        if (open && !dialog.open) {
            dialog.showModal();
            dialog.querySelector<HTMLElement>("[data-initial-focus]")?.focus();
        } else if (!open && dialog.open) {
            dialog.close();
        }

        // The notifications stand inside the modal dialog on top: outside it their buttons would be inert.
        modalsChanged();
    }, [open]);

    // Most dialogs are taken out of the page while still open. Closed before that, the dialog gives the focus back to where it
    // was; the browser does not do it for one that is only removed, and the keyboard would start from the top of the page.
    useLayoutEffect(() => {
        const dialog = ref.current;
        return () => {
            dialog?.close();
            modalsChanged();
        };
    }, []);

    return (
        // The backdrop click closes like Escape, which the native dialog handles from the keyboard.
        // eslint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-noninteractive-element-interactions -- see above
        <dialog
            ref={ref}
            className={[styles.dialog, wide && styles.wide, full && styles.full].filter(Boolean).join(" ")}
            onCancel={(event) => {
                // React passes on the event of what is inside too: Escape in a dialog opened from this one, or a file picker
                // closed without a choice.
                if (event.target === event.currentTarget) {
                    event.preventDefault();
                    close();
                }
            }}
            onClose={(event) => {
                // A browser lets a page refuse Escape only once and then closes the dialog by itself: it is opened again and
                // closed like by the button, so a locked one stays and the page learns of the others.
                const dialog = event.currentTarget;
                if (event.target === dialog && open && !dialog.open && dialog.isConnected) {
                    dialog.showModal();
                    close();
                }
            }}
            aria-labelledby={titleId}
            aria-describedby={description ? descriptionId : undefined}
            onPointerDown={(event) => {
                pressedOnBackdrop.current = event.target === event.currentTarget;
            }}
            onClick={(event) => {
                // A click on the dialog element itself (not its content) is a click on the backdrop — when it also started
                // there: selecting text in a field and letting go outside the panel keeps the form open.
                const backdrop = pressedOnBackdrop.current && event.target === event.currentTarget;
                pressedOnBackdrop.current = false;
                if (backdrop) {
                    close();
                }
            }}
        >
            <div className={styles.inner}>
                <header className={styles.header}>
                    <div className={styles.heading}>
                        <h2 id={titleId} className={styles.title}>
                            {title}
                        </h2>
                        {description && (
                            <p id={descriptionId} className={styles.description}>
                                {description}
                            </p>
                        )}
                    </div>
                    <Button variant="ghost" size="sm" iconOnly icon={X} disabled={locked} onClick={close}>
                        {t`Закрити`}
                    </Button>
                </header>
                {children}
                {actions && <DialogActions>{actions}</DialogActions>}
            </div>
        </dialog>
    );
}

/**
 * The buttons at the bottom of a dialog (cancel first, the action last, on the right; full width on phones). Dialogs
 * pass them as `actions`; a form inside a dialog puts this row at its end, so its submit button stays in the form.
 * @param props The props.
 * @param props.children The buttons.
 * @returns The row.
 */
export function DialogActions({ children }: { readonly children: ReactNode }) {
    return <div className={styles.actions}>{children}</div>;
}
