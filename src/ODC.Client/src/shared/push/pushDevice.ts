import { findSubscription, fingerprintOf, pushSupport, subscribeBrowser } from "./browserPush";
import { pushApi } from "./pushApi";

/**
 * The cookie that remembers which of the person's browsers this one is: the fingerprint of its subscription, nothing of the
 * person. A sign-in that ended by itself empties the storage of the browser (`Clear-Site-Data`), the service worker and its
 * subscription included, and only cookies stay; {@link renewPush} then brings the notifications back.
 */
const cookieName = "__Host-odc.push";

/**
 * The lock of whoever changes the subscription of this browser: one tab at a time.
 */
const lockName = "odc-push";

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
        // Another tab must not take the new subscription for a stranger's before the server knows it.
        await navigator.locks.request(lockName, () => subscribe(publicKey));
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
 * Brings the notifications of this browser in line with the signed-in person: they come back in a browser whose storage was
 * emptied when the person had them on here, and those of somebody else end (review R6-E02). Quiet: a failure leaves them as
 * they are, and the settings say so.
 */
export async function renewPush(): Promise<void> {
    if (pushSupport() !== "supported" || Notification.permission !== "granted") {
        return;
    }

    // One tab at a time: another one would take the browser just renewed for a stranger's.
    await navigator.locks.request(lockName, renew).catch(() => undefined);
}

/**
 * Asks the server whose the subscription of this browser is. One that is not the person's goes away — whoever had it closed
 * the browser without signing out, and the push service then tells the cabinet that it is gone —; a gone one that
 * {@link cookieName} names is renewed, if it is the person's.
 */
async function renew(): Promise<void> {
    const former = remembered();
    const subscription = await findSubscription();
    if (former === null && subscription === null) {
        return;
    }

    const { publicKey, devices } = await pushApi.settings();
    const current = subscription ? await fingerprintOf(subscription.endpoint) : null;
    if (devices.some((known) => known.fingerprint === current)) {
        return;
    }

    await subscription?.unsubscribe();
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
