// Draws docs/images/architecture.svg: every part of the cabinet, what it talks to and how.
// Run it after a change of the architecture: node tools/ArchitectureDiagram/draw.mjs
// The marks of technologies are those of Simple Icons (CC0), the others are drawn here in Lucide's stroke style.
import { readFileSync, writeFileSync } from "node:fs";

const marks = JSON.parse(readFileSync(new URL("./icons.json", import.meta.url), "utf8"));
const strokes = {
    key: "M15.5 7.5a4 4 0 1 1-3.7 5.5L4 20.8M4 20.8V17M4 20.8h3.5M7.5 17.2 10 14.8",
    file: "M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8zM14 2v6h6M8 13h8M8 17h6",
    archive: "M3 4h18v5H3zM5 9v10a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V9M10 13h4",
    shield: "M12 2l8 3v7c0 5-3.5 8.5-8 10-4.500-1.500-8-5-8-10V5zM9 12l2 2 4-4",
    mail: "M3 5h18v14H3zM3 6l9 7 9-7",
    bell: "M6 9a6 6 0 0 1 12 0c0 6 2.500 7 2.500 7h-17S6 15 6 9M10 20a2.200 2.200 0 0 0 4 0",
    link: "M10 13a5 5 0 0 0 7.500.500l3-3a5 5 0 0 0-7-7L12 5M14 11a5 5 0 0 0-7.500-.500l-3 3a5 5 0 0 0 7 7L12 19",
    users: "M9 11a4 4 0 1 0 0-8 4 4 0 0 0 0 8M2 21a7 7 0 0 1 14 0M16 3.500a4 4 0 0 1 0 7M18 14.500a7 7 0 0 1 4 6.500",
    stamp: "M5 21h14M6 17h12v-3a2 2 0 0 0-2-2h-2c-1 0-1-1.500 0-3.500a3.500 3.500 0 1 0-4 0c1 2 1 3.500 0 3.500H8a2 2 0 0 0-2 2z",
    terminal: "M4 17l6-5-6-5M12 19h8",
    plug: "M9 2v6M15 2v6M6 8h12v4a6 6 0 0 1-12 0zM12 18v4",
    zap: "M13 2 4 14h7l-1 8 9-12h-7z",
    report: "M4 3h16v18H4zM8 17v-4M12 17V8M16 17v-6",
    load: "M12 15V3M7 8l5-5 5 5M4 15v4a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-4",
    cpu: "M6 6h12v12H6zM9 2v4M15 2v4M9 18v4M15 18v4M2 9h4M2 15h4M18 9h4M18 15h4",
};
const color = { ink: "#111", muted: "#5c5c5c", line: "#9a9a9a", db: "#336791", files: "#8a5a00", broker: "#c2410c", live: "#b91c1c", proc: "#15803d", out: "#6d28d9", logs: "#0369a1", jobs: "#a21caf" };
const parts = [];
const esc = (text) => text.replace(/&/g, "&amp;").replace(/</g, "&lt;");

/** Writes a text; `anchor` is start, middle or end. */
function text(x, y, value, { size = 13, weight = 400, fill = color.ink, anchor = "start" } = {}) {
    parts.push(`<text x="${x}" y="${y}" font-size="${size}" font-weight="${weight}" fill="${fill}" text-anchor="${anchor}">${esc(value)}</text>`);
}

/** Draws a mark of a technology or an icon in a square of `size`. */
function icon(name, x, y, size = 24, fill = color.ink) {
    const scale = size / 24;
    parts.push(
        marks[name]
            ? `<path transform="translate(${x} ${y}) scale(${scale})" fill="${fill}" d="${marks[name]}"/>`
            : `<path transform="translate(${x} ${y}) scale(${scale})" fill="none" stroke="${fill}" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" d="${strokes[name]}"/>`,
    );
}

/** Draws a part: an icon, a name and what it does, a line each. */
function box(x, y, w, h, name, title, lines = [], { fill = "#fff", mark = color.ink, dashed = false } = {}) {
    parts.push(`<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="12" fill="${fill}" stroke="${color.ink}" stroke-width="1.4"${dashed ? ' stroke-dasharray="6 5"' : ""}/>`);
    icon(name, x + 14, y + 13, 24, mark);
    text(x + 48, y + 31, title, { size: 15.5, weight: 700 });
    lines.forEach((line, i) => text(x + 16, y + 60 + i * 19, line, { size: 12.5, fill: color.muted }));
}

/** Draws a zone: a tinted area with a caption. */
function zone(x, y, w, h, title) {
    parts.push(`<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="18" fill="#f6f6f5" stroke="#dcdcda"/>`);
    text(x + 18, y + 26, title.toUpperCase(), { size: 11.5, weight: 700, fill: color.muted });
}

/** Draws a connection through points, with an arrow at its end (and its start). */
function link(points, stroke, { both = false, end = true, dashed = false } = {}) {
    const id = Object.keys(color).find((name) => color[name] === stroke);
    parts.push(
        `<polyline points="${points.map((p) => p.join(",")).join(" ")}" fill="none" stroke="${stroke}" stroke-width="2" stroke-linejoin="round"` +
            `${dashed ? ' stroke-dasharray="6 5"' : ""}${end ? ` marker-end="url(#a-${id})"` : ""}${both ? ` marker-start="url(#a-${id})"` : ""}/>`,
    );
}

/** Writes the caption of a connection on a light plate. */
function label(x, y, value, fill, anchor = "middle") {
    const width = value.length * 6.5 + 12;
    const left = anchor === "middle" ? x - width / 2 : anchor === "end" ? x - width : x;
    parts.push(`<rect x="${left}" y="${y - 13}" width="${width}" height="18" rx="5" fill="#fff" opacity=".94"/>`);
    text(left + width / 2, y, value, { size: 11.5, weight: 600, fill, anchor: "middle" });
}

/** Draws one of the services of reports and imports: a tinted panel inside a process. */
function service(x, y, w, h, name, title, lines) {
    parts.push(`<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="10" fill="#fbf0fc" stroke="${color.jobs}" stroke-width="1.6"/>`);
    icon(name, x + 12, y + 11, 20, color.jobs);
    text(x + 39, y + 27, title, { size: 13.5, weight: 700 });
    lines.forEach((line, i) => text(x + 12, y + 50 + i * 17, line, { size: 12, fill: color.muted }));
}

// Zones.
zone(24, 96, 292, 680, "Хто користується");
zone(636, 96, 470, 1080, "Кабінет: один код, три ролі процесу");
zone(1216, 96, 300, 1080, "Внутрішні служби");
zone(1636, 96, 320, 1080, "Зовнішні системи");
zone(24, 1276, 1932, 222, "Дані, копії та спостереження");
zone(24, 1522, 1932, 190, "Як працюють нові сервіси: звіти й завантаження");

// People and programs.
box(40, 136, 260, 252, "react", "Браузер", ["React 19, TypeScript, Vite", "живі повідомлення через SignalR", "Окремі воркери сторінки:", "• підпис: бібліотека ІІТ EUSign,", "  ключ і пароль не виходять", "  з браузера", "• читання PDF: без мережі", "• сповіщення Web Push"], { mark: "#0891b2" });
box(40, 408, 260, 126, "users", "Відвідувачі", ["без облікового запису: підписання", "за запрошенням або свого файлу,", "перевірка друкованої копії"]);
box(40, 554, 260, 126, "plug", "Програми й асистенти", ["ключі API: реєстр і документи", "MCP: читання для ШІ-асистентів", "SCIM: облікові записи організації"]);
box(40, 700, 260, 60, "terminal", "Оператор сервера");

// The proxy.
box(398, 136, 150, 624, "nginx", "nginx", ["TLS, HTTP/2", "межі запитів", "розміри файлів", "сторінка", "обслуговування"], { mark: "#009639" });
link([[300, 250], [398, 250]], color.ink, { both: true });
label(349, 238, "HTTPS, WSS", color.ink);
link([[300, 471], [398, 471]], color.ink, { both: true });
link([[300, 617], [398, 617]], color.ink, { both: true });
label(349, 605, "HTTPS", color.ink);

// The processes.
box(656, 136, 430, 150, "dotnet", "auth · сервер автентифікації", ["вхід, другий фактор, ключі доступу, профіль", "єдиний має приватний ключ, яким підписують токени", "ASP.NET Core, .NET 11 · роль Hosting:Role=Auth"], { mark: "#512bd4" });
box(656, 346, 430, 442, "dotnet", "web · API та сторінки", ["REST /api/v1, SignalR, файли клієнта, проксі підпису"], { mark: "#512bd4" });
["Organizations", "People", "Identity", "Documents", "Communication", "Notifications", "Integrations"].forEach((name, i) => {
    const x = 672 + (i % 3) * 134;
    const y = 422 + Math.floor(i / 3) * 40;
    parts.push(`<rect x="${x}" y="${y}" width="126" height="32" rx="8" fill="#111"/>`);
    text(x + 63, y + 21, name, { size: 12.5, weight: 600, fill: "#fff", anchor: "middle" });
});
text(806, 523, "7 модулів, ті самі в усіх ролях", { size: 12.5, fill: color.muted });
service(672, 552, 192, 122, "report", "Сервіс звітів", ["Excel, PDF і CSV", "у фірмовому стилі;", "до 10 000 рядків —", "одразу у відповідь"]);
service(874, 552, 192, 122, "load", "Сервіс завантаження", ["приймає таблицю:", "розмір, вид, віруси;", "шифрує й ставить", "завдання в чергу"]);
parts.push(`<rect x="672" y="684" width="394" height="90" rx="10" fill="#f6f6f5" stroke="#dcdcda"/>`);
icon("stamp", 686, 694, 20);
text(716, 710, "Платформа", { size: 13.5, weight: 700 });
["конвеєр запитів, права, аудит із ланцюжком, outbox,", "перевірка підписів: .NET та бібліотека ІІТ (ДСТУ)"].forEach((line, i) => text(686, 734 + i * 18, line, { size: 12.5, fill: color.muted }));
box(656, 848, 430, 308, "dotnet", "worker · фонова робота", [], { mark: "#512bd4" });
service(672, 896, 192, 122, "report", "Сервіс звітів", ["великі вивантаження,", "до 50 000 рядків;", "готовий файл лежить", "3 доби"]);
service(874, 896, 192, 122, "load", "Сервіс завантаження", ["перевіряє таблицю,", "звіт — людині; зберігає", "лише після її", "підтвердження"]);
["реакції на події (outbox), листи, сповіщення, вебхуки", "строки й нагадування, пошук у текстах, розпізнавання", "резервні копії, перевірка аудиту, створення організацій", "довге зберігання: доказові записи й позначки часу", "без адрес API і ключа токенів · роль Hosting:Role=Worker"].forEach((line, i) => text(672, 1044 + i * 20, line, { size: 12.5, fill: color.muted }));
link([[768, 788], [768, 848]], color.jobs);
label(871, 823, "завдання · через базу", color.jobs);
link([[548, 210], [656, 210]], color.ink);
label(602, 198, "вхід, профіль", color.ink);
link([[548, 500], [656, 500]], color.ink);
label(602, 488, "решта адрес", color.ink);
link([[840, 346], [840, 286]], color.ink);
label(960, 321, "поновлення входу · HTTP/2, mTLS", color.ink);

// Internal services.
box(1236, 206, 260, 96, "zap", "Valkey", ["живі повідомлення між процесами"], { mark: "#b91c1c" });
box(1236, 346, 260, 96, "shield", "ClamAV", ["перевірка кожного файлу", "від людини на шкідливий код"], { mark: "#15803d" });
box(1236, 536, 260, 176, "cpu", "processing", ["чужі файли без баз, ключів", "і виходу в мережу:", "• зображення: libvips → AVIF", "• .docx → PDF: LibreOffice", "• текст сканів: Tesseract", "• таблиці імпорту: XLSX, CSV"]);
box(1236, 886, 260, 116, "rabbitmq", "RabbitMQ", ["покажчики на події outbox", "сигнали «є робота», «є завдання»", "істина лишається в базі"], { mark: "#ff6600" });

// The trunks of the internal services: a color each.
for (const y of [236, 366, 880]) link([[1086, y], [1128, y]], color.live, { end: false });
link([[1128, 236], [1128, 880]], color.live, { end: false });
link([[1128, 254], [1236, 254]], color.live);
label(1176, 242, "TLS", color.live);
link([[1086, 394], [1236, 394]], color.proc);
label(1209, 382, "clamd", color.proc);
for (const y of [580, 910]) link([[1086, y], [1154, y]], color.proc, { end: false });
link([[1154, 580], [1154, 910]], color.proc, { end: false });
link([[1154, 624], [1236, 624]], color.proc);
label(1209, 612, "mTLS", color.proc);
for (const y of [264, 740, 960]) link([[1086, y], [1180, y]], color.broker, { end: false });
link([[1180, 264], [1180, 960]], color.broker, { end: false });
link([[1180, 940], [1236, 940]], color.broker);
label(1206, 928, "AMQPS", color.broker);

// Outside.
box(1656, 136, 280, 134, "openid", "Вхід організації", ["провайдери OpenID Connect", "каталоги LDAP через TLS", "перевірка витоків паролів"], { mark: "#f78c40" });
box(1656, 390, 280, 152, "stamp", "Довірчі послуги", ["надавачі: OCSP, TSP, CMP", "позначки часу й статус сертифікатів", "Довірчий список ЦЗО", "(новий чекає схвалення оператора)", "до надавачів звертається і worker"]);
box(1656, 770, 280, 78, "mail", "Поштовий сервер", ["SMTP через TLS"]);
box(1656, 868, 280, 78, "bell", "Служби Web Push", ["Google, Microsoft, Mozilla, Apple"]);
box(1656, 966, 280, 78, "telegram", "Telegram", ["бот: загальний вид сповіщення"], { mark: "#26a5e4" });
box(1656, 1064, 280, 78, "link", "Вебхуки організацій", ["HTTPS із підписом HMAC-SHA256"]);
link([[1086, 170], [1656, 170]], color.out);
label(1576, 158, "HTTPS, LDAPS", color.out);
link([[1086, 470], [1656, 470]], color.out);
label(1576, 458, "HTTPS, HTTP", color.out);
link([[1086, 1103], [1580, 1103]], color.out, { end: false });
link([[1580, 809], [1580, 1103]], color.out, { end: false });
for (const y of [809, 907, 1005, 1103]) link([[1580, y], [1656, y]], color.out);
label(1370, 1091, "лише до публічних адрес", color.out);

// Data.
box(330, 1316, 560, 166, "postgresql", "PostgreSQL 19", [], { mark: color.db });
for (const [x, w, title, lines] of [[346, 236, "master · odc", ["облікові записи, ролі, реєстр", "організацій, черга листів, новини", "журнал аудиту платформи"]], [598, 276, "база на кожну організацію", ["структура, документи, підписи, чати,", "outbox, завдання вивантажень", "та імпорту, свій журнал аудиту"]]]) {
    parts.push(`<rect x="${x}" y="1366" width="${w}" height="104" rx="10" fill="#eef4f9" stroke="${color.db}"/>`);
    text(x + 12, 1388, title, { size: 13.5, weight: 700 });
    lines.forEach((line, i) => text(x + 12, 1410 + i * 18, line, { size: 12, fill: color.muted }));
}
box(914, 1316, 260, 166, "file", "Файли", ["документи, підписи, зображення", "AES-256-GCM, ключ організації", "тека сервера або S3-сховище", "готові вивантаження: 3 доби"], { mark: color.files });
box(1198, 1316, 260, 166, "archive", "Резервні копії", ["платформа й кожна організація", "щодня; 7 днів, 4 тижні, 6 міс.", "архіви й контрольні точки аудиту", "зашифровані"], { mark: color.files });
box(1482, 1316, 206, 166, "fluentbit", "Fluent Bit", ["збирає журнали", "процесів,", "маскує особисте"], { mark: "#49bda5" });
box(1730, 1316, 206, 166, "opensearch", "OpenSearch", ["пошук у журналах,", "Dashboards", "лише з цього сервера"], { mark: "#005eb8" });
link([[1688, 1400], [1730, 1400]], color.logs);
link([[700, 1176], [700, 1316]], color.db, { both: true });
label(700, 1248, "SQL · окрема роль на кожну базу", color.db);
link([[1010, 1176], [1010, 1316]], color.files, { both: true });
label(1010, 1248, "web, worker, auth", color.files);
link([[1080, 1176], [1080, 1212], [1328, 1212], [1328, 1316]], color.files);
label(1328, 1248, "pg_dump · worker, оператор", color.files);
link([[1096, 1176], [1096, 1196], [1585, 1196], [1585, 1316]], color.logs);
label(1585, 1248, "файли журналів", color.logs);
box(40, 1316, 266, 166, "githubactions", "Випуск і встановлення", ["GitHub Actions: тести, CodeQL,", "SBOM, підписаний архів", "Docker Compose або systemd", "команда migrate готує бази"], { mark: "#2088ff" });
link([[306, 1400], [330, 1400]], color.db);
link([[270, 760], [270, 1240], [350, 1240], [350, 1316]], color.ink);
label(270, 1010, "команди: migrate, backup…", color.ink);

// The way of a large file, step by step.
[
    ["report", "Вивантаження", ["людина тисне «Експорт»", "у потрібному переліку"], ["web рахує рядки: малий файл", "віддає одразу, великий —", "завдання в базі організації"], ["worker бере завдання з правами", "саме цієї людини та формує", "Excel, PDF або CSV"], ["файл зашифровано лежить", "3 доби; про довгу роботу", "приходить сповіщення"], ["завантажує його лише вона;", "права перевіряються ще раз"]],
    ["load", "Імпорт", ["людина додає таблицю", "користувачів чи контрагентів"], ["web перевіряє розмір, вид", "і віруси, шифрує файл", "і ставить завдання"], ["processing читає таблицю", "без баз і мережі, worker", "перевіряє кожен рядок"], ["людина бачить звіт і тисне", "«Імпортувати»; з помилками", "зберегти не можна"], ["worker зберігає все разом", "або нічого; є запис в аудиті"]],
].forEach(([name, title, ...steps], row) => {
    const y = 1562 + row * 72;
    icon(name, 42, y + 18, 24, color.jobs);
    text(76, y + 35, title, { size: 14, weight: 700 });
    steps.forEach((lines, i) => {
        const x = 200 + i * 348;
        parts.push(`<rect x="${x}" y="${y}" width="324" height="62" rx="10" fill="#fff" stroke="${color.jobs}" stroke-width="1.2"/><circle cx="${x + 22}" cy="${y + 31}" r="12" fill="${color.jobs}"/>`);
        text(x + 22, y + 35.5, String(i + 1), { size: 12.5, weight: 700, fill: "#fff", anchor: "middle" });
        lines.forEach((line, n) => text(x + 46, y + 35 - (lines.length - 1) * 8 + n * 16, line, { size: 12, fill: color.muted }));
        if (i > 0) {
            link([[x - 24, y + 31], [x, y + 31]], color.jobs);
        }
    });
});

// The legend.
[["ink", "запити людей і програм"], ["db", "бази"], ["files", "файли й копії"], ["broker", "черги й сигнали"], ["live", "живі повідомлення"], ["proc", "чужі файли"], ["out", "назовні"], ["logs", "журнали"], ["jobs", "звіти й імпорт"]].reduce((x, [name, title]) => {
    link([[x, 1750], [x + 30, 1750]], color[name], { end: false });
    text(x + 38, 1754, title, { size: 12.5, fill: color.muted });
    return x + 62 + title.length * 7;
}, 40);
text(1956, 1754, "Служби навколо необов'язкові: без них усе робить один процес із PostgreSQL.", { size: 12.5, fill: color.muted, anchor: "end" });

const markers = Object.entries(color)
    .map(([name, value]) => `<marker id="a-${name}" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M0 0 10 5 0 10z" fill="${value}"/></marker>`)
    .join("");
const head =
    `<rect width="1980" height="1778" fill="#fff"/><rect x="24" y="24" width="48" height="48" rx="12" fill="#111"/>` +
    `<text x="48" y="58" font-size="28" font-weight="800" fill="#fff" text-anchor="middle">К</text>` +
    `<text x="88" y="46" font-size="23" font-weight="800" fill="#111">Кабінет організаційних документів: архітектура системи</text>` +
    `<text x="88" y="68" font-size="13.5" fill="${color.muted}">Модульний моноліт у трьох ролях, база на кожну організацію, чужі файли обробляються окремо</text>`;
writeFileSync(
    new URL("../../docs/images/architecture.svg", import.meta.url),
    `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1980 1778" font-family="Manrope, 'Segoe UI', Arial, sans-serif" role="img" aria-label="Архітектура кабінету: браузер і програми через nginx звертаються до процесів auth і web, фонову роботу виконує worker; поряд Valkey, RabbitMQ, ClamAV і служба обробки, нижче PostgreSQL, файли, копії й журнали, праворуч зовнішні системи; сервіс звітів і сервіс завантаження працюють у web і worker, їхній шлях показано покроково">` +
        `<defs>${markers}</defs>${head}${parts.join("\n")}</svg>\n`,
);
