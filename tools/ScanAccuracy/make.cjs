// Makes the test set of the measurement of scan recognition: pages of Ukrainian office documents drawn by a real browser
// and spoiled the way scanners and phone cameras spoil them, each with the text it holds. Nothing of it is a real document:
// every name, number and address is made up.
//   node make.cjs <folder of the client (for Playwright)> <output folder>
const fs = require("node:fs");
const path = require("node:path");
const { createRequire } = require("node:module");

const [, , clientFolder, output] = process.argv;
const { chromium } = createRequire(path.join(clientFolder, "package.json"))("@playwright/test");

/** The documents: a heading, paragraphs and, for some, a table. */
const documents = [
    {
        id: "order",
        title: "НАКАЗ",
        lines: [
            "ТОВАРИСТВО З ОБМЕЖЕНОЮ ВІДПОВІДАЛЬНІСТЮ «ПІВДЕННИЙ ВІТЕР»",
            "15 березня 2026 року № 47-к м. Одеса",
            "Про затвердження графіка відпусток на 2026 рік",
            "Відповідно до статті 79 Кодексу законів про працю України та з метою забезпечення безперервної роботи підприємства НАКАЗУЮ:",
            "1. Затвердити графік відпусток працівників на 2026 рік згідно з додатком 1.",
            "2. Керівникам структурних підрозділів ознайомити працівників із графіком під підпис до 31 березня 2026 року.",
            "3. Начальнику відділу кадрів Коваленко О. П. повідомляти працівників про дату початку відпустки не пізніше ніж за два тижні.",
            "4. Головному бухгалтеру Шевчуку І. М. забезпечити виплату відпускних не пізніше ніж за три дні до початку відпустки.",
            "5. Контроль за виконанням цього наказу залишаю за собою.",
            "Директор Григорій МЕЛЬНИЧЕНКО",
            "З наказом ознайомлені: Коваленко О. П., Шевчук І. М., Ґудзь Є. Ю.",
        ],
    },
    {
        id: "letter",
        title: "ЛИСТ",
        lines: [
            "КОМУНАЛЬНЕ ПІДПРИЄМСТВО «МІСЬКСВІТЛО»",
            "вул. Соборна, 18, м. Вінниця, 21050, тел. (0432) 55-01-27, e-mail: office@misksvitlo.example",
            "від 02.04.2026 № 318/05-12 на № 94 від 27.03.2026",
            "Директору ПП «Будсервіс-Захід» Ткаченку В. А.",
            "Щодо погодження строків виконання робіт",
            "Шановний Вікторе Андрійовичу!",
            "Розглянувши Ваше звернення, повідомляємо, що підприємство погоджує перенесення строку завершення робіт з реконструкції мереж зовнішнього освітлення на вулиці Київській до 30 червня 2026 року.",
            "Звертаємо увагу, що згідно з пунктом 7.3 договору № 112 від 14.01.2026 за кожен день прострочення нараховується пеня у розмірі 0,1 % вартості невиконаних робіт.",
            "Просимо до 10 квітня 2026 року надати оновлений календарний графік і кошторис у форматі PDF та Microsoft Excel.",
            "З повагою",
            "Заступник директора з технічних питань Оксана ЇЖАКЕВИЧ",
            "Виконавець: Мар'яна Філь, тел. 067 555 01 42",
        ],
    },
    {
        id: "contract",
        title: "ДОГОВІР ПОСТАВКИ № 58/26",
        lines: [
            "м. Львів 21 травня 2026 року",
            "Фізична особа-підприємець Бондар Наталія Сергіївна, РНОКПП 3012456789, надалі «Постачальник», з однієї сторони, та Товариство з обмеженою відповідальністю «Карпатська кав'ярня», код ЄДРПОУ 40112233, в особі директора Савчука Юрія Євгеновича, який діє на підставі Статуту, надалі «Покупець», з другої сторони, уклали цей договір про таке.",
            "1. Постачальник зобов'язується передати у власність Покупця обладнання згідно зі специфікацією, а Покупець — прийняти й оплатити його.",
            "2. Загальна сума договору становить 186 450,00 грн (сто вісімдесят шість тисяч чотириста п'ятдесят гривень 00 копійок), у тому числі ПДВ 31 075,00 грн.",
            "3. Оплата здійснюється на рахунок UA21 3223 1300 0002 6007 2335 6600 1 в АТ «Укрексімбанк» протягом п'яти банківських днів після підписання видаткової накладної.",
            "4. Строк поставки — до 15 червня 2026 року. Гарантійний строк — 24 місяці.",
            "5. Договір набирає чинності з моменту підписання і діє до 31 грудня 2026 року.",
            "6. Усі зміни й доповнення оформлюються додатковими угодами, підписаними обома сторонами.",
        ],
    },
    {
        id: "act",
        title: "АКТ № 204",
        lines: [
            "приймання-передачі виконаних робіт (наданих послуг)",
            "м. Харків 30 червня 2026 року",
            "Ми, що нижче підписалися, представник Замовника — ТОВ «Слобожанський логістичний центр» Руденко Дмитро Іванович і представник Виконавця — ТОВ «Айті-Підтримка» Журавель Світлана Олегівна, склали цей акт про те, що Виконавець надав, а Замовник прийняв такі послуги:",
        ],
        table: [
            ["№", "Найменування послуги", "Кількість", "Ціна, грн", "Сума, грн"],
            ["1", "Обслуговування серверів", "2", "7 500,00", "15 000,00"],
            ["2", "Налаштування мережі Wi-Fi", "1", "4 280,50", "4 280,50"],
            ["3", "Резервне копіювання даних", "12", "950,00", "11 400,00"],
            ["4", "Консультації користувачів, год", "36", "420,00", "15 120,00"],
        ],
        after: [
            "Загальна вартість послуг без ПДВ — 45 800,50 грн, ПДВ 20 % — 9 160,10 грн, разом до сплати — 54 960,60 грн.",
            "Сторони претензій одна до одної не мають. Акт складено у двох примірниках, по одному для кожної зі сторін.",
            "Від Замовника: Руденко Д. І. Від Виконавця: Журавель С. О.",
        ],
    },
    {
        id: "application",
        title: "ЗАЯВА",
        lines: [
            "Директорові Чернігівського обласного центру зайнятості Петренку А. Б.",
            "інженера відділу інформаційних технологій Ярмоленко Євгенії Миколаївни",
            "Прошу надати мені щорічну основну відпустку тривалістю 14 календарних днів з 6 липня до 19 липня 2026 року включно.",
            "Також прошу виплатити матеріальну допомогу на оздоровлення у розмірі посадового окладу відповідно до пункту 4.2 колективного договору.",
            "На час моєї відпустки обов'язки щодо супроводу електронного документообігу прошу покласти на провідного інженера Цюпу Б. Й.",
            "Адреса для листування: вул. Шевченка, 95, кв. 12, м. Чернігів, 14000.",
            "18 червня 2026 року Ярмоленко Є. М.",
            "Погоджено: начальник відділу Щербина Х. Ф., 19.06.2026",
        ],
    },
    {
        id: "certificate",
        title: "ДОВІДКА № 77",
        lines: [
            "ДЕРЖАВНИЙ ЗАКЛАД «ПОЛТАВСЬКИЙ ФАХОВИЙ КОЛЕДЖ ТРАНСПОРТУ»",
            "код ЄДРПОУ 02547891, вул. Європейська, 41, м. Полтава, 36000",
            "Видана Ґонтарю Любомиру Юліановичу, 2007 року народження, про те, що він справді навчається на третьому курсі денної форми здобуття освіти за спеціальністю 275 «Транспортні технології» (група ТТ-31).",
            "Форма фінансування — за кошти державного бюджету. Строк навчання — з 1 вересня 2023 року до 30 червня 2027 року.",
            "Стипендію за січень — червень 2026 року призначено в розмірі 1 510 грн на місяць, усього нараховано 9 060 грн.",
            "Довідку видано для подання до управління соціального захисту населення за місцем проживання.",
            "Довідка дійсна протягом одного місяця з дня видачі.",
            "Дата видачі: 4 вересня 2026 року",
            "Директор Зіновій ЯЦЮК Секретар Уляна ЧУЙКО",
        ],
    },
];

/** How a page is spoiled: the resolution, the font and what lies over the text. */
const variants = [
    { id: "clean-sans", dpi: 300, font: "Arial", type: "png" },
    { id: "clean-serif", dpi: 300, font: "'Times New Roman'", type: "png" },
    { id: "typewriter", dpi: 300, font: "'Courier New'", type: "png" },
    { id: "low-150dpi", dpi: 150, font: "'Times New Roman'", type: "png" },
    { id: "turned", dpi: 300, font: "'Times New Roman'", type: "png", page: "transform: rotate(1.6deg) scale(0.96);" },
    { id: "blurred-pale", dpi: 200, font: "Arial", type: "png", page: "filter: blur(0.5px) contrast(0.55) brightness(1.15);" },
    { id: "noisy-jpeg", dpi: 200, font: "'Times New Roman'", type: "jpeg", quality: 30, noise: 0.5 },
    { id: "stamped", dpi: 300, font: "'Times New Roman'", type: "png", stamp: true },
    {
        id: "photo",
        dpi: 200,
        font: "Arial",
        type: "jpeg",
        quality: 60,
        page: "transform: perspective(1400px) rotateY(7deg) rotateX(3deg) rotate(-1deg) scale(0.9);",
        light: true,
        noise: 0.25,
    },
    { id: "small-print", dpi: 300, font: "Arial", type: "png", size: 8.5 },
];

// What of a photographed page spoils the reading: each part alone and in pairs (OCR_SET=causes).
if (process.env.OCR_SET === "causes") {
    const tilt = "transform: perspective(1400px) rotateY(7deg) rotateX(3deg) rotate(-1deg) scale(0.9);";
    variants.length = 0;
    variants.push(
        { id: "tilt", dpi: 200, font: "Arial", type: "jpeg", quality: 60, page: tilt },
        { id: "light", dpi: 200, font: "Arial", type: "jpeg", quality: 60, light: true },
        { id: "grain", dpi: 200, font: "Arial", type: "jpeg", quality: 60, noise: 0.25 },
        { id: "light-grain", dpi: 200, font: "Arial", type: "jpeg", quality: 60, light: true, noise: 0.25 },
        { id: "tilt-light", dpi: 200, font: "Arial", type: "jpeg", quality: 60, page: tilt, light: true },
        { id: "tilt-grain", dpi: 200, font: "Arial", type: "jpeg", quality: 60, page: tilt, noise: 0.25 },
    );
}

// The photographed page of the service's tests, as small as it can be and still show the difference (OCR_SET=fixture).
if (process.env.OCR_SET === "fixture") {
    const tilt = "transform: perspective(1400px) rotateY(7deg) rotateX(3deg) rotate(-1deg) scale(0.9);";
    variants.length = 0;
    for (const [dpi, quality] of [[200, 30], [200, 18], [170, 25], [150, 30]]) {
        variants.push({ id: `photo-${dpi}-${quality}`, dpi, font: "Arial", type: "jpeg", quality, page: tilt, light: true, noise: 0.25 });
    }

    documents.splice(1);
}

/**
 * Escapes a text for HTML.
 * @param {string} text The text.
 * @returns {string} The escaped text.
 */
function escape(text) {
    return text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
}

/**
 * Writes the page of a document.
 * @param {typeof documents[number]} document The document.
 * @param {typeof variants[number]} variant How it is spoiled.
 * @returns {string} The HTML.
 */
function pageOf(document, variant) {
    const table = document.table
        ? `<table>${document.table.map((row, at) => `<tr>${row.map((cell) => (at === 0 ? `<th>${escape(cell)}</th>` : `<td>${escape(cell)}</td>`)).join("")}</tr>`).join("")}</table>`
        : "";
    const noise = variant.noise
        ? `<svg class="over" style="opacity:${variant.noise}"><filter id="n"><feTurbulence type="fractalNoise" baseFrequency="0.9" numOctaves="2" seed="7"/><feColorMatrix values="0 0 0 0 0  0 0 0 0 0  0 0 0 0 0  0 0 0 -1.4 1.1"/></filter><rect width="100%" height="100%" filter="url(#n)"/></svg>`
        : "";
    const light = variant.light ? `<div class="over" style="background: linear-gradient(115deg, rgba(0,0,0,0.28), rgba(0,0,0,0) 55%, rgba(120,90,0,0.12));"></div>` : "";
    const stamp = variant.stamp
        ? `<div class="stamp"><span>ДЛЯ ДОКУМЕНТІВ</span></div><svg class="scribble" viewBox="0 0 300 120"><path d="M5 80 C 40 10, 70 110, 100 50 S 150 20, 170 70 S 230 100, 295 30" fill="none" stroke="#1a2a8a" stroke-width="3"/></svg>`
        : "";
    return `<!doctype html><html lang="uk"><meta charset="utf-8"><style>
        html, body { margin: 0; background: #d9d6cf; }
        .sheet { width: 794px; height: 1123px; overflow: hidden; position: relative; background: #d9d6cf; }
        .paper { position: absolute; inset: 0; background: #fdfdfb; padding: 76px 68px 60px 94px; box-sizing: border-box; font: ${variant.size ?? 12}pt/1.4 ${variant.font}, serif; color: #141414; ${variant.page ?? ""} }
        h1 { font-size: 1.15em; text-align: center; margin: 0 0 0.8em; letter-spacing: 0.06em; }
        p { margin: 0 0 0.7em; text-align: justify; }
        table { border-collapse: collapse; width: 100%; margin: 0.6em 0 0.9em; font-size: 0.92em; }
        th, td { border: 1px solid #222; padding: 0.25em 0.45em; text-align: left; }
        .over { position: absolute; inset: 0; width: 100%; height: 100%; pointer-events: none; }
        .stamp { position: absolute; right: 120px; bottom: 170px; width: 150px; height: 150px; border: 4px double #2a3aa0; border-radius: 50%; color: #2a3aa0; opacity: 0.7; display: grid; place-items: center; font: bold 11px Arial; transform: rotate(-14deg); }
        .scribble { position: absolute; right: 250px; bottom: 210px; width: 260px; opacity: 0.8; }
    </style><div class="sheet"><div class="paper"><div id="text"><h1>${escape(document.title)}</h1>${document.lines.map((line) => `<p>${escape(line)}</p>`).join("")}${table}${(document.after ?? []).map((line) => `<p>${escape(line)}</p>`).join("")}</div>${stamp}</div>${light}${noise}</div></html>`;
}

/**
 * The text a page holds, in the order a person reads it.
 * @param {typeof documents[number]} document The document.
 * @returns {string} The text.
 */
function truthOf(document) {
    return [document.title, ...document.lines, ...(document.table ?? []).map((row) => row.join(" ")), ...(document.after ?? [])].join("\n");
}

(async () => {
    fs.mkdirSync(path.join(output, "in"), { recursive: true });
    const browser = await chromium.launch({ channel: "msedge" });
    let made = 0;
    for (const variant of variants) {
        const context = await browser.newContext({ viewport: { width: 794, height: 1123 }, deviceScaleFactor: variant.dpi / 96 });
        const page = await context.newPage();
        for (const document of documents) {
            await page.setContent(pageOf(document, variant));
            await page.evaluate(() => document.fonts.ready);
            const name = `${document.id}.${variant.id}`;
            const picture = await page.locator(".sheet").screenshot({ type: variant.type, ...(variant.type === "jpeg" ? { quality: variant.quality } : {}) });
            fs.writeFileSync(path.join(output, "in", `${name}.${variant.type === "jpeg" ? "jpg" : "png"}`), picture);
            fs.writeFileSync(path.join(output, "in", `${name}.txt`), truthOf(document));
            made++;

            // The way of a PDF without text: the same picture as the only thing of a page.
            if (variant.id === "clean-serif" || variant.id === "noisy-jpeg") {
                const sheet = await context.newPage();
                const data = `data:image/${variant.type};base64,${picture.toString("base64")}`;
                await sheet.setContent(`<style>@page{size:A4;margin:0}html,body{margin:0}img{width:210mm;height:297mm;display:block}</style><img src="${data}">`);
                fs.writeFileSync(path.join(output, "in", `${document.id}.pdf-${variant.id}.pdf`), await sheet.pdf({ printBackground: true, preferCSSPageSize: true }));
                fs.writeFileSync(path.join(output, "in", `${document.id}.pdf-${variant.id}.txt`), truthOf(document));
                await sheet.close();
                made++;
            }
        }

        await context.close();
    }

    await browser.close();
    console.log(`made ${made} scans of ${documents.length} documents in ${variants.length} conditions (and two as PDF)`);
})().catch((error) => {
    console.log(`failed: ${error.message}`);
    process.exit(1);
});
