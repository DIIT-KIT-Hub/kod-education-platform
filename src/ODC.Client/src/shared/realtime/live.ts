import { HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection, type IRetryPolicy } from "@microsoft/signalr";
import { useEffect, useEffectEvent } from "react";
import { api } from "@/shared/api/client";
import { organizationBase } from "@/shared/api/organization";

/**
 * The address of the server hub (LiveHub): under the API of the page's organization, signed-in users only.
 */
const hubUrl = `${organizationBase}/api/v1/live`;

/**
 * The pauses between reconnect attempts (the last one repeats): a chat must come back after any outage.
 */
const retryDelays = [0, 1000, 3000, 5000, 10_000, 20_000, 30_000];

/**
 * A connection that drops within this time after coming up counts as a failed attempt.
 */
const shortLife = 10_000;

/**
 * When the connection last came up.
 */
let upSince = 0;

/**
 * How many times in a row the connection dropped soon after coming up (the pauses grow with it, so a server that
 * closes every new connection is not hammered).
 */
let shortLived = 0;

/**
 * Notes that the connection dropped.
 */
function noteDrop(): void {
    shortLived = Date.now() - upSince < shortLife ? shortLived + 1 : 0;
}

/**
 * The pause before the next attempt.
 * @param attempts The failed attempts so far.
 * @returns The pause in milliseconds.
 */
function pause(attempts: number): number {
    return retryDelays[Math.min(attempts + shortLived, retryDelays.length - 1)] ?? 30_000;
}

/**
 * Reconnects with growing pauses for as long as the sign-in stands: a failed attempt may mean that it ended, which stops the
 * connection.
 */
const retryPolicy: IRetryPolicy = {
    nextRetryDelayInMilliseconds: ({ previousRetryCount }) => {
        if (held) {
            return null;
        }

        if (previousRetryCount > 0 && connection) {
            void signInStands(connection);
        }

        return pause(previousRetryCount);
    },
};

/**
 * The one SignalR connection of the application; created on first use and shared by every page that listens.
 */
let connection: HubConnection | null = null;

/**
 * The start of the connection on its way: every caller waits for the same one (a join sent while it connects would
 * fail).
 */
let starting: Promise<void> | null = null;

/**
 * The question to the server whether the sign-in stands, on its way: everything that failed together shares it.
 */
let asking: Promise<boolean> | null = null;

/**
 * How long the server may take to say whether the sign-in stands.
 */
const askTimeout = 10_000;

/**
 * The number of components that listen; the connection stays up while there are any.
 */
let listenerCount = 0;

/**
 * The pending restart after the server closed the connection.
 */
let restartTimer: ReturnType<typeof setTimeout> | undefined;

/**
 * The number of restarts in a row that failed (for the pause before the next one).
 */
let failedStarts = 0;

/**
 * Whether nothing is started for now: the cabinet is closed to this person (a maintenance), so the server would refuse every
 * new connection. A connection that is up stays up.
 */
let held = false;

/**
 * Called after the connection came back: the pages load their data again (messages may have been missed meanwhile).
 */
const reconnectListeners = new Set<() => void>();

/**
 * Tells the pages to catch up after the connection came back.
 */
function resume(): void {
    upSince = Date.now();
    reconnectListeners.forEach((listener) => listener());
}

/**
 * Starts a connection, or waits for its start already on its way: every caller (a page that begins to listen, a restart
 * after the server closed it) shares one start, so nobody gets a connection that is still connecting.
 * @param hub The connection.
 * @returns Resolves when it is up.
 */
function startOnce(hub: HubConnection): Promise<void> {
    if (!starting) {
        const start = hub.start().then(() => {
            upSince = Date.now();
        });
        starting = start;
        const done = () => {
            if (starting === start) {
                starting = null;
            }
        };
        start.then(done, done);
    }

    return starting;
}

/**
 * Asks the server whether the sign-in stands. Its 401 leads the page to the sign-in like that of any other call of the API
 * client; the connection is given up with it, so nothing knocks again for a sign-in that ended. No answer, or another one,
 * decides nothing.
 * @param hub The connection that failed.
 * @returns False when the sign-in ended.
 */
async function askSignIn(hub: HubConnection): Promise<boolean> {
    try {
        const { response } = await api.GET("/api/v1/auth/session", { signal: AbortSignal.timeout(askTimeout) });
        if (response.status !== 401) {
            return true;
        }
    } catch {
        return true;
    }

    if (connection === hub) {
        await disconnectLive().catch(() => undefined);
    }

    return false;
}

/**
 * Tells whether the sign-in stands, with one question at a time.
 * @param hub The connection that failed.
 * @returns False when the sign-in ended.
 */
function signInStands(hub: HubConnection): Promise<boolean> {
    if (!asking) {
        const question = askSignIn(hub).finally(() => {
            if (asking === question) {
                asking = null;
            }
        });
        asking = question;
    }

    return asking;
}

/**
 * Tries again after a start that failed or a connection the server closed, unless the sign-in ended with it.
 */
async function recover(): Promise<void> {
    const hub = connection;
    if (!held && hub && (await signInStands(hub)) && connection === hub && listenerCount > 0) {
        scheduleRestart();
    }
}

/**
 * Starts the connection again after a pause: the server closes it when the access token of the connection expires (the next
 * start authenticates with a fresh one), when the sign-in ends and when it shuts down.
 * @param delay The pause before it, in milliseconds.
 * @param catchUp Whether the pages load their data again once it is up: not for a first connection, which missed nothing.
 */
function scheduleRestart(delay = pause(failedStarts), catchUp = true): void {
    clearTimeout(restartTimer);
    if (held) {
        return;
    }

    restartTimer = setTimeout(() => {
        const hub = connection;
        if (held || !hub || listenerCount === 0 || hub.state !== HubConnectionState.Disconnected) {
            return;
        }

        startOnce(hub)
            .then(() => {
                failedStarts = 0;
                if (catchUp) {
                    resume();
                }
            })
            .catch(() => {
                failedStarts++;
                void recover();
            });
    }, delay);
}

/**
 * Counts a component that begins or stops listening.
 * @param change One more or one fewer.
 */
function countListener(change: 1 | -1): void {
    listenerCount += change;
}

/**
 * The connection of the application, created on first use and not started yet.
 * @returns The connection.
 */
function hubOf(): HubConnection {
    if (!connection) {
        const hub = new HubConnectionBuilder()
            .withUrl(hubUrl, { withCredentials: true })
            .withAutomaticReconnect(retryPolicy)
            .configureLogging(import.meta.env.DEV ? LogLevel.Warning : LogLevel.Error)
            .build();
        hub.onreconnecting(noteDrop);
        hub.onreconnected(() => resume());
        hub.onclose(() => {
            noteDrop();
            if (connection === hub && listenerCount > 0) {
                void recover();
            }
        });
        connection = hub;
    }

    return connection;
}

/**
 * Starts the connection once; reconnects on its own after network failures and restarts after the server closed it.
 * @returns Resolves when the connection is up.
 */
async function connect(): Promise<void> {
    const hub = hubOf();
    if (held) {
        return;
    }

    if (starting || hub.state === HubConnectionState.Disconnected) {
        await startOnce(hub);
    }
}

/**
 * Keeps the connection up while a component is shown and listens to a hub message.
 * @param message The hub message.
 * @param handler Called with the message arguments.
 * @param onReconnected Called after the connection came back (catch up on what was missed).
 */
export function useLiveEvent(message: string, handler: (...args: never[]) => void, onReconnected?: () => void): void {
    const onMessage = useEffectEvent((...args: unknown[]) => (handler as (...values: unknown[]) => void)(...args));
    const onBack = useEffectEvent(() => onReconnected?.());

    useEffect(() => {
        const listener = (...args: unknown[]) => onMessage(...args);
        const reconnected = () => onBack();
        countListener(1);
        reconnectListeners.add(reconnected);
        // Registered before the start, not after it: a first start that fails is repeated, and the page must hear the
        // connection that comes up then.
        const hub = hubOf();
        hub.on(message, listener);
        void connect().catch(() => {
            // The page works without live updates; a restart is attempted while someone listens.
            void recover();
        });

        return () => {
            countListener(-1);
            reconnectListeners.delete(reconnected);
            hub.off(message, listener);
        };
    }, [message]);
}

/**
 * Calls a hub method when the connection is up (signals that may be lost, like "typing").
 * @param method The hub method.
 * @param args The arguments.
 */
export function sendLive(method: string, ...args: unknown[]): void {
    if (connection?.state === HubConnectionState.Connected) {
        void connection.send(method, ...args).catch(() => undefined);
    }
}

/**
 * Holds the connection back or lets it go. While the cabinet is closed to the person, the server refuses a new connection:
 * knocking every half a minute from every open page would only load a server that is being worked on. A connection that is
 * up is left alone, and one that drops meanwhile is not started again. Let go, the connection starts if somebody listens.
 * @param hold Whether to hold it back.
 * @param delay The pause before the start when it is let go, in milliseconds: the pages of all people must not come back
 * in the same moment.
 */
export function holdLive(hold: boolean, delay = 0): void {
    if (held === hold) {
        return;
    }

    held = hold;
    clearTimeout(restartTimer);
    const hub = connection;
    if (!hold && hub && listenerCount > 0 && !starting && hub.state === HubConnectionState.Disconnected) {
        failedStarts = 0;
        scheduleRestart(delay, upSince > 0);
    }
}

/**
 * Ends the connection (sign-out): the server must not keep pushing to a signed-out page.
 * @returns Resolves when stopped.
 */
export async function disconnectLive(): Promise<void> {
    const hub = connection;
    connection = null;
    starting = null;
    asking = null;
    clearTimeout(restartTimer);
    await hub?.stop();
}
