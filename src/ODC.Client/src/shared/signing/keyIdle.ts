import { useLingui } from "@lingui/react/macro";
import { useEffect, useEffectEvent } from "react";
import { toast } from "@/shared/ui/Toast";

/** How long a key is held while the person does nothing and nothing is signed, in milliseconds. */
export const keyIdleLimit = 5 * 60_000;

/**
 * Lets a key go that nobody uses (review R6-E06): any movement of the person counts, and so does the signing itself, during
 * which the key does not wait. Every window and page that keeps a read key calls it.
 * @param waits Whether a key is held and waits for the person.
 * @param release Lets the key go; the person is told why.
 */
export function useKeyIdleLimit(waits: boolean, release: () => void): void {
    const { t } = useLingui();
    const expire = useEffectEvent(() => {
        release();
        toast(t`Ключ вивільнено, бо Ви довго нічого не робили. Щоб продовжити, зчитайте його ще раз.`, { tone: "info" });
    });

    useEffect(() => {
        if (!waits) {
            return;
        }

        let timer = setTimeout(expire, keyIdleLimit);
        const again = () => {
            clearTimeout(timer);
            timer = setTimeout(expire, keyIdleLimit);
        };
        window.addEventListener("pointerdown", again, true);
        window.addEventListener("keydown", again, true);
        // A long document is read by the wheel alone (review R3-F03).
        window.addEventListener("wheel", again, { capture: true, passive: true });
        return () => {
            clearTimeout(timer);
            window.removeEventListener("pointerdown", again, true);
            window.removeEventListener("keydown", again, true);
            window.removeEventListener("wheel", again, true);
        };
    }, [waits]);
}
