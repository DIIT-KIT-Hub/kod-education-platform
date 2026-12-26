import { useLingui } from "@lingui/react/macro";
import { useEffect, useRef, useState } from "react";
import { formatClock } from "@/shared/i18n/format";
import { watchSession, type SessionEnd, type SessionWatchHandle } from "@/shared/session/sessionWatch";
import { Button } from "@/shared/ui/Button";
import { Dialog } from "@/shared/ui/Dialog";

/**
 * Keeps the sign-in of a person at work and warns before it ends: of an idle one, which any movement or the button
 * prolongs, and of the longest time after a sign-in, which nothing does.
 * @returns The warning, or nothing.
 */
export function SessionWatch() {
    const { t } = useLingui();
    const [end, setEnd] = useState<SessionEnd | null>(null);
    const [read, setRead] = useState(false);
    const watch = useRef<SessionWatchHandle | null>(null);

    useEffect(() => {
        const running = watchSession((near) => {
            setEnd(near);
            if (!near) {
                setRead(false);
            }
        });
        watch.current = running;
        return () => {
            running.stop();
            watch.current = null;
        };
    }, []);

    if (!end || (!end.canExtend && read)) {
        return null;
    }

    const clock = formatClock(new Date(end.at).toISOString());

    /**
     * Closes the warning: the person is here, or has read that the end cannot be moved.
     */
    function close(): void {
        if (end?.canExtend) {
            watch.current?.stay();
        } else {
            setRead(true);
        }
    }

    return (
        <Dialog
            open
            onClose={close}
            title={end.canExtend ? t`Ви ще тут?` : t`Сеанс скоро завершиться`}
            actions={
                <Button onClick={close} data-initial-focus={end.canExtend || undefined}>
                    {end.canExtend ? t`Продовжити роботу` : t`Зрозуміло`}
                </Button>
            }
        >
            {/* The end of the longest time meets people who are typing: the focus goes to the text, so their next key does
                not press the button before they have read it. */}
            <p tabIndex={-1} data-initial-focus={end.canExtend ? undefined : true}>
                {end.canExtend
                    ? t`Ви давно нічого не робили в кабінеті, тому о ${clock} сеанс завершиться. Незбережені зміни буде втрачено.`
                    : t`О ${clock} сеанс завершиться, бо він діє обмежений час. Збережіть роботу, а потім увійдіть знову.`}
            </p>
        </Dialog>
    );
}
