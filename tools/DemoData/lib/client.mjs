// A browser-like client of the cabinet's API: cookies, the antiforgery token, JSON, and patience with the limits.

/** Waits. */
export const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

/** How often a guest's refused request is sent again while their admission is on its way, and the pause between. */
const admissionAttempts = 30;
const admissionPause = 2500;

/** An answer the caller did not expect. */
export class ApiError extends Error {
    /**
     * @param {string} method The method.
     * @param {string} path The address.
     * @param {number} status The status.
     * @param {string} text The body.
     */
    constructor(method, path, status, text) {
        let problem = null;
        try {
            problem = text.startsWith('{') ? JSON.parse(text) : null;
        } catch {
            problem = null;
        }

        super(`${method} ${path}: ${status} ${problem?.code ?? ''} ${(problem?.detail ?? problem?.title ?? text).slice(0, 300)}`.trim());
        this.status = status;
        this.code = problem?.code ?? null;
        this.problem = problem;
    }
}

/** A browser: one person's cookies and antiforgery token. */
export class Browser {
    /**
     * @param {string} site The address of the cabinet, without a trailing slash.
     * @param {string} [prefix] The prefix of an organization's addresses (`/o/CODE`), or nothing.
     * @param {Browser} [owner] The browser whose cookies this view shares.
     * @param {boolean} [isGuest] Whether the person only takes part there: their admission may still be on its way.
     */
    constructor(site, prefix = '', owner = null, isGuest = false) {
        this.site = site;
        this.prefix = prefix;
        this.owner = owner;
        this.isGuest = isGuest;
        this.cookies = owner ? owner.cookies : new Map();
        this.token = null;
        this.context = null;
        this.requests = 0;
    }

    /** The browser that holds the cookies and the token. */
    get root() {
        return this.owner ?? this;
    }

    /**
     * The same person at the addresses of an organization.
     * @param {string | null} code The organization's code, or nothing for the plain addresses.
     * @param {boolean} [isGuest] Whether the person only takes part there, admitted by a route or a chat.
     * @returns {Browser} A view that shares the sign-in.
     */
    in(code, isGuest = false) {
        return new Browser(this.site, code ? `/o/${code}` : '', this.root, isGuest);
    }

    /**
     * Sends a request once.
     * @param {string} method The method.
     * @param {string} path The address, beginning with `/api` or `/media`.
     * @param {unknown} [body] An object (JSON), FormData, a string, bytes or nothing.
     * @param {Record<string, string>} [headers] Other headers.
     * @returns {Promise<Response>} The answer.
     */
    async once(method, path, body, headers = {}) {
        const root = this.root;
        const all = { Origin: this.site, ...headers };
        if (root.cookies.size > 0) {
            all.Cookie = [...root.cookies].map(([name, value]) => `${name}=${value}`).join('; ');
        }

        if (method !== 'GET' && root.token && !('X-CSRF-TOKEN' in all)) {
            all['X-CSRF-TOKEN'] = root.token;
        }

        let payload = body;
        if (body !== undefined && body !== null && !(body instanceof FormData) && typeof body !== 'string' && !(body instanceof Uint8Array)) {
            payload = JSON.stringify(body);
            all['Content-Type'] = 'application/json';
        }

        root.requests++;
        const response = await fetch(this.site + this.prefix + path, { method, headers: all, body: payload ?? undefined, redirect: 'manual' });
        for (const line of response.headers.getSetCookie()) {
            const [pair, ...attributes] = line.split(';');
            const at = pair.indexOf('=');
            const name = pair.slice(0, at).trim();
            const value = pair.slice(at + 1);
            if (value === '' || attributes.some(a => /^\s*(max-age=0|expires=Thu, 01 Jan 1970)/i.test(a))) {
                root.cookies.delete(name);
            } else {
                root.cookies.set(name, value);
            }
        }

        return response;
    }

    /**
     * Sends a request, waiting and asking again while a limit or a busy service says to (429 and 503 with `Retry-After`).
     * @param {string} method The method.
     * @param {string} path The address.
     * @param {unknown} [body] The body.
     * @param {Record<string, string>} [headers] Other headers.
     * @returns {Promise<{ status: number, text: string, response: Response }>} The answer with its text.
     */
    async send(method, path, body, headers = {}) {
        for (let attempt = 0; ; attempt++) {
            // A form is read once: build it again for another attempt.
            const response = await this.once(method, path, typeof body === 'function' ? body() : body, headers);
            const text = method === 'GET' && /avif|octet-stream|pdf|zip|image\//.test(response.headers.get('content-type') ?? '')
                ? ''
                : await response.text();
            const wait = Number(response.headers.get('retry-after') ?? '0');
            if ((response.status === 429 || response.status === 503) && attempt < 12 && wait <= 180) {
                await sleep((wait > 0 ? wait : 5) * 1000 + 250);
                continue;
            }

            return { status: response.status, text, response };
        }
    }

    /**
     * Sends a request and reads the JSON of the answer.
     * @param {string} method The method.
     * @param {string} path The address.
     * @param {unknown} [body] The body.
     * @param {number[]} [expected] The statuses that are no error.
     * @returns {Promise<any>} The answer, or null when it has no body.
     */
    async json(method, path, body, expected = [200, 201, 202, 204]) {
        let { status, text } = await this.send(method, path, body);
        // A guest is admitted after the request that named them, by the outbox: with a worker that is a moment later,
        // and a read keeps the former rights for up to a minute.
        for (let attempt = 0; this.isGuest && attempt < admissionAttempts && status === 403 && text.includes('permission_required'); attempt++) {
            await sleep(admissionPause);
            ({ status, text } = await this.send(method, path, body));
        }

        if (!expected.includes(status)) {
            throw new ApiError(method, this.prefix + path, status, text);
        }

        return /^[[{"]/.test(text) ? JSON.parse(text) : null;
    }

    /** Reads a list. */
    get(path) {
        return this.json('GET', path);
    }

    /** Creates something. */
    post(path, body = {}) {
        return this.json('POST', path, body);
    }

    /** Replaces something. */
    put(path, body = {}) {
        return this.json('PUT', path, body);
    }

    /** Removes something. */
    delete(path) {
        return this.json('DELETE', path);
    }

    /**
     * Reads every page of a list.
     * @param {string} path The address, with or without a query.
     * @param {number} [most] The most items to read.
     * @returns {Promise<any[]>} The items.
     */
    async all(path, most = 5000) {
        const items = [];
        for (let page = 1; items.length < most; page++) {
            const answer = await this.get(`${path}${path.includes('?') ? '&' : '?'}Page=${page}&PageSize=100`);
            const rows = Array.isArray(answer) ? answer : answer?.items ?? [];
            items.push(...rows);
            if (Array.isArray(answer) || !answer?.hasNext || rows.length === 0) {
                break;
            }
        }

        return items;
    }

    /**
     * Imports a table: the worker checks it, the check is confirmed and the worker saves it.
     * @param {string} kind The kind of the import.
     * @param {unknown} body The form with the file.
     * @returns {Promise<any>} What was imported.
     */
    async import(kind, body) {
        let job = await this.json('POST', `/api/v1/imports/${kind}`, body);
        const path = `/api/v1/jobs/${job.id}`;
        for (let asked = 0; asked < 600; asked++) {
            if (job.state === 'AwaitingConfirmation') {
                if (!job.canConfirm) {
                    throw new Error(`refused: ${JSON.stringify(job.report?.problems.slice(0, 3))}`);
                }

                job = await this.post(`${path}/confirmation`);
            } else if (job.state === 'Succeeded') {
                return job.report;
            } else if (job.state !== 'Queued' && job.state !== 'Running') {
                throw new Error(`the import ended as ${job.state}: ${job.error}`);
            }

            await sleep(1000);
            job = await this.get(path);
        }

        throw new Error('the import did not end in ten minutes');
    }

    /**
     * Downloads a file.
     * @param {string} path The address.
     * @returns {Promise<Buffer>} Its bytes.
     */
    async download(path) {
        for (let attempt = 0; ; attempt++) {
            const response = await this.once('GET', path);
            const wait = Number(response.headers.get('retry-after') ?? '0');
            if ((response.status === 429 || response.status === 503) && attempt < 12 && wait <= 180) {
                await response.arrayBuffer();
                await sleep((wait > 0 ? wait : 5) * 1000 + 250);
                continue;
            }

            if (response.status !== 200) {
                throw new ApiError('GET', this.prefix + path, response.status, await response.text());
            }

            return Buffer.from(await response.arrayBuffer());
        }
    }

    /** Reads the context again: the antiforgery token follows the identity. */
    async refresh() {
        const root = this.root;
        root.context = await root.json('GET', '/api/v1/auth/context');
        root.token = root.context.antiforgeryToken;
        return root.context;
    }
}
