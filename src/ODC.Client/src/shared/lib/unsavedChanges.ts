import { useLingui } from "@lingui/react/macro";
import { useEffect } from "react";
import { useBlocker } from "react-router";
import { confirm } from "@/shared/ui/ConfirmHost";
import { useTouched } from "./editedRecord";

/**
 * Asks before the person leaves a form with changes that were not saved: a question of the cabinet for a move inside it,
 * the browser's own one for closing the tab or reloading. A change of the view of the same page is no departure.
 * @param isDirty Whether something would be lost now; asked at the moment of leaving, so a handler that has just saved
 * the form answers no.
 * @param loss What would be lost, for a page that is no form; by default "the changes made".
 */
export function useUnsavedChanges(isDirty: () => boolean, loss?: string): void {
    const { t } = useLingui();
    useTouched(isDirty);
    const blocker = useBlocker(({ currentLocation, nextLocation }) => currentLocation.pathname !== nextLocation.pathname && isDirty());

    useEffect(() => {
        if (blocker.state !== "blocked") {
            return;
        }

        void confirm({
            title: t`Вийти без збереження?`,
            text: loss ?? t`Внесені зміни буде втрачено.`,
            confirmText: t`Вийти без збереження`,
            danger: true,
        }).then((leave) => (leave ? blocker.proceed() : blocker.reset()));
    }, [blocker, loss, t]);

    useEffect(() => {
        /**
         * Lets the browser ask before the page goes away.
         * @param event The event.
         */
        function ask(event: BeforeUnloadEvent): void {
            if (isDirty()) {
                event.preventDefault();
            }
        }

        window.addEventListener("beforeunload", ask);
        return () => window.removeEventListener("beforeunload", ask);
    }, [isDirty]);
}
