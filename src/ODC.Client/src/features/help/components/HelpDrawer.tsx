import { useLingui } from "@lingui/react/macro";
import { X } from "lucide-react";
import { useEffect, useLayoutEffect, useRef } from "react";
import { Button } from "@/shared/ui/Button";
import styles from "./HelpLayout.module.css";
import { HelpNav } from "./HelpNav";

/**
 * Props of {@link HelpDrawer}.
 */
interface HelpDrawerProps {
    /** Called once it is closed (Escape, the cross, the backdrop, a chosen page). */
    readonly onClose: () => void;
}

/**
 * The contents of the manual on a phone or a tablet: a modal dialog at the left edge, so the browser keeps the focus
 * inside and closes it by Escape. The layout draws it only while it is open.
 * @param props What to do when it closes.
 * @returns The drawer.
 */
export function HelpDrawer({ onClose }: HelpDrawerProps) {
    const { t } = useLingui();
    const dialog = useRef<HTMLDialogElement>(null);

    // A layout effect: the contents bring the current page into view in an effect of their own, which needs the drawer to
    // be on the screen by then.
    useLayoutEffect(() => {
        const element = dialog.current;
        if (element && !element.open) {
            element.showModal();
            element.querySelector<HTMLElement>('[aria-current="page"]')?.focus({ preventScroll: true });
        }
    }, []);

    // A window made wide enough for the column has no drawer; a modal dialog out of sight would block the page.
    useEffect(() => {
        const wide = window.matchMedia("(min-width: 1024px)");
        wide.addEventListener("change", onClose);
        return () => wide.removeEventListener("change", onClose);
    }, [onClose]);

    /**
     * Closes the dialog, then tells the layout: until it is closed the page behind it takes no focus.
     */
    function close(): void {
        dialog.current?.close();
        onClose();
    }

    return (
        // The backdrop click closes like Escape, which the native dialog handles from the keyboard.
        // eslint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-noninteractive-element-interactions -- see above
        <dialog
            ref={dialog}
            className={styles.drawer}
            aria-label={t`Зміст довідки`}
            onCancel={(event) => {
                event.preventDefault();
                close();
            }}
            onClose={onClose}
            onClick={(event) => {
                if (event.target === event.currentTarget) {
                    close();
                }
            }}
        >
            <div className={styles.drawerInner}>
                <div className={styles.drawerHeader}>
                    <strong>{t`Зміст довідки`}</strong>
                    <Button variant="ghost" size="sm" iconOnly icon={X} onClick={close}>
                        {t`Закрити`}
                    </Button>
                </div>
                <HelpNav onNavigate={close} />
            </div>
        </dialog>
    );
}
