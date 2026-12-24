import { findSubscription, fingerprintOf, pushSupport, subscribeBrowser } from "./browserPush";
import { pushApi } from "./pushApi";

/**
 * The cookie that remembers which of the person's browsers this one is: the fingerprint of its subscription, nothing of the
 * person. A sign-in that ended by itself empties the storage of the browser (`Clear-Site-Data`), the service worker and its
 * subscription included, and only cookies stay; {@link renewPush} then brings the notifications back.
 */
const cookieName = "__Host-odc.push";

/**
 * How long signing out waits for the notifications to be turned off, in milliseconds.
 */
const signOutPatience = 3000;

/**
 * Turns the notifications on in this browser. Call it from a click: a browser asks for the permission only then.
 * @param publicKey The cabinet's public key.
 * @returns The person's answer; the notifications are on when it is `granted`.
 */
export async function turnPushOn(publicKey: string): Promise<NotificationPermission> {
    const permission = await Notification.requestPermission();
    if (permission === "granted") {
        await subscribe(publicKey);
    }

    return permission;
}

/**
 * Turns the notifications off in this browser.
 * @param id Its identifier at the server.
 */
export async function turnPushOff(id: string): Promise<void> {
    await pushApi.remove(id);
    remember(null);
    const subscription = await findSubscription();
    await subscription?.unsubscribe();
}

/**
 * Turns the notifications off as the person signs out, so whoever uses this browser next sees none of them. It never fails
 * and never holds the sign-out for long: the server also forgets a subscription its push service no longer knows.
 */
export async function forgetPush(): Promise<void> {
    remember(null);
    if (pushSupport() !== "supported") {
        return;
    }

    const patience = AbortSignal.timeout(signOutPatience);
    const waited = new Promise<void>((resolve) => patience.addEventListener("abort", () => resolve(), { once: true }));
    await Promise.race([removeSubscription(patience).catch(() => undefined), waited]);
}

/**
 * Brings the notifications back in a browser whose storage was emptied, when the signed-in person had them on here. Quiet:
 * a failure leaves them off, and the settings say so.
 */
export async function renewPush(): Promise<void> {
    if (pushSupport() !== "supported" || Notification.permission !== "granted" || remembered() === null) {
        return;
    }

    // One tab at a time: another one would take the browser just renewed for a stranger's.
    await navigator.locks.request("odc-push", renew).catch(() => undefined);
}

/**
 * Renews the subscription that {@link cookieName} names, if it is gone and the person's.
 */
async function renew(): Promise<void> {
    const former = remembered();
    const current = await findSubscription();
    if (former === null || (current && (await fingerprintOf(current.endpoint)) === former)) {
        return;
    }

    const { publicKey, devices } = await pushApi.settings();
    const device = devices.find((known) => known.fingerprint === former);
    if (!device || !publicKey) {
        // Turned off from another device, or somebody else signed in here.
        remember(null);
        return;
    }

    await pushApi.remove(device.id);
    await subscribe(publicKey);
}

/**
 * Subscribes this browser and tells the server.
 * @param publicKey The cabinet's public key.
 */
async function subscribe(publicKey: string): Promise<void> {
    const subscription = await subscribeBrowser(publicKey);
    const { p256dh = "", auth = "" } = subscription.toJSON().keys ?? {};
    try {
        await pushApi.subscribe({ endpoint: subscription.endpoint, p256dh, auth });
    } catch (failure) {
        await subscription.unsubscribe();
        throw failure;
    }

    remember(await fingerprintOf(subscription.endpoint));
}

/**
 * Removes the subscription of this browser, here and at the server.
 * @param signal Gives the request up.
 */
async function removeSubscription(signal: AbortSignal): Promise<void> {
    const subscription = await findSubscription();
    if (subscription) {
        await Promise.allSettled([pushApi.removeEndpoint(subscription.endpoint, signal), subscription.unsubscribe()]);
    }
}

/**
 * Reads the cookie.
 * @returns The fingerprint, or null without one.
 */
function remembered(): string | null {
    const found = document.cookie.split("; ").find((pair) => pair.startsWith(`${cookieName}=`));
    return found?.slice(cookieName.length + 1) || null;
}

/**
 * Writes the cookie for a year, or removes it.
 * @param fingerprint The fingerprint, or null to forget this browser.
 */
function remember(fingerprint: string | null): void {
    document.cookie = `${cookieName}=${fingerprint ?? ""}; Path=/; Secure; SameSite=Strict; Max-Age=${fingerprint ? 31_536_000 : 0}`;
}
