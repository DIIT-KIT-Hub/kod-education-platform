import { toBase64Url } from "@/shared/lib/passkeys";

/**
 * The notifications of this browser (Web Push): the service worker, the permission and the subscription. Nothing here talks
 * to the server (`pushDevice.ts` does).
 */

/**
 * The service worker (`public/push-worker.js`): at the root, since a worker serves only what lies under it.
 */
const workerAddress = "/push-worker.js";

/**
 * Whether this browser can show notifications: `needs-install` is an iPhone or iPad, where only a site added to the home
 * screen can.
 */
export type PushSupport = "supported" | "needs-install" | "unsupported";

/**
 * What this browser says of its notifications.
 */
export interface BrowserPush {
    /** Whether it can show them. */
    readonly support: PushSupport;
    /** Whether the person allowed them. */
    readonly permission: NotificationPermission;
    /** The fingerprint of its subscription ({@link fingerprintOf}); null without one. */
    readonly fingerprint: string | null;
}

/**
 * Tells whether this browser can show notifications.
 * @returns The answer.
 */
export function pushSupport(): PushSupport {
    if ("serviceWorker" in navigator && "PushManager" in window && "Notification" in window) {
        return "supported";
    }

    // An iPad calls itself a Mac; no Mac has a touch screen.
    const isTablet = /Macintosh/u.test(navigator.userAgent) && navigator.maxTouchPoints > 1;
    return isTablet || /iPhone|iPad/u.test(navigator.userAgent) ? "needs-install" : "unsupported";
}

/**
 * Reads the state of this browser.
 * @returns The state.
 */
export async function readBrowserPush(): Promise<BrowserPush> {
    const support = pushSupport();
    if (support !== "supported") {
        return { support, permission: "default", fingerprint: null };
    }

    const subscription = await findSubscription();
    return {
        support,
        permission: Notification.permission,
        fingerprint: subscription ? await fingerprintOf(subscription.endpoint) : null,
    };
}

/**
 * Finds the subscription of this browser.
 * @returns The subscription, or null without one.
 */
export async function findSubscription(): Promise<PushSubscription | null> {
    const registration = await navigator.serviceWorker.getRegistration("/");
    return (await registration?.pushManager.getSubscription()) ?? null;
}

/**
 * Subscribes this browser anew: a former subscription may belong to another account or to a former key of the cabinet.
 * @param publicKey The cabinet's public key (base64url).
 * @returns The subscription.
 */
export async function subscribeBrowser(publicKey: string): Promise<PushSubscription> {
    await navigator.serviceWorker.register(workerAddress, { scope: "/" });
    const { pushManager } = await navigator.serviceWorker.ready;
    const former = await pushManager.getSubscription();
    await former?.unsubscribe();
    return pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: publicKey });
}

/**
 * What the server knows a subscription by in its answers, so it never tells the address again: the SHA-256 of the address.
 * @param endpoint The address of the subscription.
 * @returns The fingerprint (base64url).
 */
export async function fingerprintOf(endpoint: string): Promise<string> {
    return toBase64Url(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(endpoint)));
}
