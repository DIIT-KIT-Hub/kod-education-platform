import type { Page } from "@playwright/test";

/**
 * Something the layout of a page got wrong, found by measuring the rendered page (never by reading its styles).
 */
export interface LayoutFinding {
    /** What is wrong (`page-overflow`, `placeholder-clipped`, `adornment-displaced`, `popover-outside-viewport`, …). */
    readonly kind: string;
    /** An `error` fails the sweep; a `note` is listed for the eye (a value of the data that is longer than its field). */
    readonly severity: "error" | "note";
    /** The element: its tag, role and name, and the heading it stands under. */
    readonly element: string;
    /** The numbers behind the finding. */
    readonly detail: string;
    /** Where the element is on the page: left, top, width, height (CSS pixels). */
    readonly box: readonly [number, number, number, number];
}

/**
 * What a check of the layout looks at.
 */
export interface LayoutOptions {
    /** A selector of the parts to check (the open panels); the whole page when left out. */
    readonly root?: string;
    /** Whether every control is scrolled into view and asked what covers it. */
    readonly hitTest?: boolean;
    /** Whether the elements with errors get a red outline (for a screenshot); `clearMarks` takes them off. */
    readonly mark?: boolean;
}

/**
 * Measures the page (or its open panels) and lists what breaks the rules of docs/UI-FILTERS-AND-SPACING.md: the page
 * never scrolls sideways, no control leaves the screen or is cut by its container, a placeholder and a short value fit
 * in their field, an icon stays inside its control and never lies over the text, nothing covers a control.
 * @param page The page.
 * @param options What to check.
 * @returns The findings.
 */
export async function inspectLayout(page: Page, options: LayoutOptions = {}): Promise<LayoutFinding[]> {
    return page.evaluate((given) => {
        const findings: LayoutFinding[] = [];
        const roots = given.root ? [...document.querySelectorAll<HTMLElement>(given.root)] : [document.body];
        // The room the page has: the root keeps the room of its scrollbar (`scrollbar-gutter: stable`) and counts it into
        // its `clientWidth`, so a page or a panel measured by that could reach 15 px under the scrollbar unnoticed.
        const viewportWidth = Math.min(document.documentElement.clientWidth, document.documentElement.getBoundingClientRect().width);
        const viewportHeight = window.innerHeight;
        const seen = new Set<string>();
        const canvas = document.createElement("canvas").getContext("2d", { willReadFrequently: true });

        /**
         * The text of an element in one line, shortened.
         * @param text The text.
         * @returns At most 60 characters.
         */
        const brief = (text: string | null | undefined): string => {
            const line = (text ?? "").replace(/\s+/g, " ").trim();
            return line.length > 60 ? `${line.slice(0, 57)}…` : line;
        };

        /**
         * Names an element for a reader of the report.
         * @param element The element.
         * @returns Its tag, role, name and the heading it stands under.
         */
        const describe = (element: Element): string => {
            const tag = element.tagName.toLowerCase();
            const role = element.getAttribute("role");
            const type = element instanceof HTMLInputElement ? `[${element.type}]` : "";
            const labelled = element.getAttribute("aria-labelledby");
            const label =
                element.getAttribute("aria-label") ??
                (labelled ? document.getElementById(labelled.split(" ")[0] ?? "")?.textContent : null) ??
                (element instanceof HTMLInputElement || element instanceof HTMLTextAreaElement
                    ? (element.labels?.[0]?.textContent ?? element.placeholder ?? element.name)
                    : null) ??
                element.getAttribute("title") ??
                element.textContent;
            let heading = "";
            for (let scope = element.parentElement; scope && !heading; scope = scope.parentElement) {
                const found = scope.querySelector("h1, h2, h3, legend, [role='heading']");
                if (found && !found.contains(element)) {
                    heading = brief(found.textContent);
                }
            }

            return `${tag}${type}${role ? `[${role}]` : ""} «${brief(label)}»${heading ? ` under «${heading}»` : ""}`;
        };

        /**
         * Records a finding once.
         * @param kind What is wrong.
         * @param severity Whether it fails the sweep.
         * @param element The element.
         * @param detail The numbers.
         */
        const add = (kind: string, severity: "error" | "note", element: Element, detail: string): void => {
            const rect = element.getBoundingClientRect();
            const name = describe(element);
            const key = `${kind}|${name}|${Math.round(rect.left)}|${Math.round(rect.top + window.scrollY)}`;
            if (seen.has(key)) {
                return;
            }

            seen.add(key);
            findings.push({
                kind,
                severity,
                element: name,
                detail,
                box: [
                    Math.round(rect.left + window.scrollX),
                    Math.round(rect.top + window.scrollY),
                    Math.round(rect.width),
                    Math.round(rect.height),
                ],
            });
            if (given.mark && severity === "error" && element instanceof HTMLElement) {
                element.dataset["layoutMarked"] = element.style.outline;
                element.style.outline = "2px solid #e11d48";
            }
        };

        /**
         * Whether an element is drawn: laid out, not transparent, not hidden for the eye only (a visually hidden label).
         * @param element The element.
         * @returns Whether a person sees it.
         */
        /** Whether an element is one of those hidden from the eye and kept for screen readers. */
        const readersOnly = new WeakMap<Element, boolean>();

        const isShown = (element: Element): boolean => {
            if (!element.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true }) || element.closest("[inert]")) {
                return false;
            }

            const rect = element.getBoundingClientRect();
            if (rect.width < 2 || rect.height < 2) {
                return false;
            }

            // A name kept for screen readers alone hides everything inside it too (an icon, a nested label).
            for (let node: Element | null = element; node && node !== document.body; node = node.parentElement) {
                let hidden = readersOnly.get(node);
                if (hidden === undefined) {
                    const style = getComputedStyle(node);
                    hidden = style.clipPath === "inset(50%)" || style.clip.startsWith("rect(0");
                    readersOnly.set(node, hidden);
                }

                if (hidden) {
                    return false;
                }
            }

            return true;
        };

        /**
         * The part of a picture its frames inside a control show: a picture that grows under the pointer (a card's
         * photo) is cut by its frame, so it is the frame's edge that the person sees.
         * @param picture The picture.
         * @param control The control that holds it.
         * @returns The edges of what is shown.
         */
        const shownBox = (picture: Element, control: Element): { left: number; right: number; top: number; bottom: number } => {
            const rect = picture.getBoundingClientRect();
            let [left, right, top, bottom] = [rect.left, rect.right, rect.top, rect.bottom];
            for (let node = picture.parentElement; node && control.contains(node); node = node.parentElement) {
                const style = getComputedStyle(node);
                const box = node.getBoundingClientRect();
                if (style.overflowX !== "visible") {
                    left = Math.max(left, box.left + node.clientLeft);
                    right = Math.min(right, box.left + node.clientLeft + node.clientWidth);
                }

                if (style.overflowY !== "visible") {
                    top = Math.max(top, box.top + node.clientTop);
                    bottom = Math.min(bottom, box.top + node.clientTop + node.clientHeight);
                }
            }

            return { left, right, top, bottom };
        };

        /**
         * What the containers of an element leave of it: how much they cut off on each axis, and whether one of them
         * scrolls sideways (what it holds is reached by scrolling and is never "off the screen").
         * @param element The element.
         * @returns The cut on each axis, the part left and the scrolling container.
         */
        const clipping = (element: Element): { cutX: number; cutY: number; leftX: number; leftY: number; scrollsX: boolean } => {
            const rect = element.getBoundingClientRect();
            let [left, right, top, bottom] = [rect.left, rect.right, rect.top, rect.bottom];
            let scrollsX = false;
            let scrollsY = false;
            for (let node: Element | null = element; node && node !== document.documentElement; node = node.parentElement) {
                const style = getComputedStyle(node);
                if (node !== element) {
                    const box = node.getBoundingClientRect();
                    const [innerLeft, innerTop] = [box.left + node.clientLeft, box.top + node.clientTop];
                    if (style.overflowX === "auto" || style.overflowX === "scroll") {
                        scrollsX ||= node.scrollWidth > node.clientWidth + 1;
                    } else if (style.overflowX !== "visible" && !scrollsX) {
                        left = Math.max(left, innerLeft);
                        right = Math.min(right, innerLeft + node.clientWidth);
                    }

                    if (style.overflowY === "auto" || style.overflowY === "scroll") {
                        scrollsY ||= node.scrollHeight > node.clientHeight + 1;
                    } else if (style.overflowY !== "visible" && !scrollsY) {
                        top = Math.max(top, innerTop);
                        bottom = Math.min(bottom, innerTop + node.clientHeight);
                    }
                }

                // The top layer and a fixed box are cut by nothing above them.
                if (style.position === "fixed" || node.matches(":popover-open, dialog[open]")) {
                    break;
                }
            }

            const [leftX, leftY] = [Math.max(0, right - left), Math.max(0, bottom - top)];
            return { cutX: rect.width - leftX, cutY: rect.height - leftY, leftX, leftY, scrollsX };
        };

        /**
         * Reads a CSS colour as numbers (whatever its notation: the canvas resolves it).
         * @param color The colour.
         * @returns Red, green, blue (0–255) and alpha (0–1).
         */
        const rgba = (color: string): [number, number, number, number] => {
            if (!canvas) {
                return [0, 0, 0, 0];
            }

            canvas.clearRect(0, 0, 1, 1);
            canvas.fillStyle = "#000";
            canvas.fillStyle = color;
            canvas.fillRect(0, 0, 1, 1);
            const [r = 0, g = 0, b = 0, a = 0] = canvas.getImageData(0, 0, 1, 1).data;
            return [r, g, b, a / 255];
        };

        /**
         * The colour behind an element: its own background over those of its parents.
         * @param element The element.
         * @returns Red, green and blue.
         */
        const backdropOf = (element: Element): [number, number, number] => {
            const layers: [number, number, number, number][] = [];
            for (let node: Element | null = element; node; node = node.parentElement) {
                const layer = rgba(getComputedStyle(node).backgroundColor);
                if (layer[3] > 0) {
                    layers.push(layer);
                    if (layer[3] >= 0.999) {
                        break;
                    }
                }
            }

            let result: [number, number, number] = getComputedStyle(document.documentElement).colorScheme.includes("dark")
                ? [0, 0, 0]
                : [255, 255, 255];
            for (const [r, g, b, a] of layers.reverse()) {
                result = [r * a + result[0] * (1 - a), g * a + result[1] * (1 - a), b * a + result[2] * (1 - a)];
            }

            return result;
        };

        /**
         * The contrast of a text colour on a background (WCAG 2.2, 1.4.3).
         * @param text The colour of the text.
         * @param back The background.
         * @returns The ratio, 1 to 21.
         */
        const contrast = (text: [number, number, number, number], back: [number, number, number]): number => {
            const mixed = [0, 1, 2].map((i) => (text[i] ?? 0) * text[3] + (back[i] ?? 0) * (1 - text[3]));
            const luminance = (c: number[]): number => {
                const [r = 0, g = 0, b = 0] = c.map((v) => {
                    const s = v / 255;
                    return s <= 0.04045 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
                });
                return 0.2126 * r + 0.7152 * g + 0.0722 * b;
            };
            const [a, b] = [luminance(mixed), luminance(back)];
            return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
        };

        /**
         * The width a text takes in the font of a style.
         * @param text The text.
         * @param style The computed style.
         * @returns The width in pixels.
         */
        const widthOf = (text: string, style: CSSStyleDeclaration): number => {
            if (!canvas) {
                return 0;
            }

            canvas.font = `${style.fontStyle} ${style.fontWeight} ${style.fontSize} ${style.fontFamily}`;
            const spacing = Number.parseFloat(style.letterSpacing) || 0;
            return canvas.measureText(text).width + spacing * text.length;
        };

        /**
         * The box the texts of an element take together (text nodes only, a visually hidden one left out).
         * @param element The element.
         * @returns The edges, or null without a text.
         */
        const textBox = (element: Element): { left: number; right: number; top: number; bottom: number } | null => {
            const walker = document.createTreeWalker(element, NodeFilter.SHOW_TEXT);
            const range = document.createRange();
            let box: { left: number; right: number; top: number; bottom: number } | null = null;
            for (let node = walker.nextNode(); node; node = walker.nextNode()) {
                const parent = node.parentElement;
                if (!node.textContent?.trim() || !parent || !isShown(parent) || getComputedStyle(parent).position === "absolute") {
                    continue;
                }

                // What a part of the control cuts (a label ended with an ellipsis) is not on the screen.
                let clip: DOMRect | null = null;
                for (let part: Element | null = parent; part && part !== element.parentElement; part = part.parentElement) {
                    const style = getComputedStyle(part);
                    if (style.overflowX !== "visible" || style.overflowY !== "visible") {
                        clip = part.getBoundingClientRect();
                        break;
                    }
                }

                range.selectNodeContents(node);
                for (const rect of range.getClientRects()) {
                    const left = clip ? Math.max(rect.left, clip.left) : rect.left;
                    const right = clip ? Math.min(rect.right, clip.right) : rect.right;
                    const top = clip ? Math.max(rect.top, clip.top) : rect.top;
                    const bottom = clip ? Math.min(rect.bottom, clip.bottom) : rect.bottom;
                    if (right > left && bottom > top) {
                        box = box
                            ? {
                                  left: Math.min(box.left, left),
                                  right: Math.max(box.right, right),
                                  top: Math.min(box.top, top),
                                  bottom: Math.max(box.bottom, bottom),
                              }
                            : { left, right, top, bottom };
                    }
                }
            }

            return box;
        };

        const round = (value: number): number => Math.round(value * 10) / 10;
        const coarse = window.matchMedia("(pointer: coarse)").matches;
        const controlSelector =
            "button, a[href], input:not([type='hidden']), select, textarea, summary, [role='button'], [role='combobox'], [role='tab'], " +
            "[role='checkbox'], [role='switch'], [role='radio'], [role='menuitem'], [role='option']";
        const textTypes = new Set(["text", "search", "email", "tel", "url", "password", "number", ""]);

        for (const root of roots) {
            const controls = [...root.querySelectorAll<HTMLElement>(controlSelector)].filter(isShown);
            for (const control of controls) {
                const rect = control.getBoundingClientRect();
                const style = getComputedStyle(control);
                const clip = clipping(control);
                if (clip.leftX < 1 || clip.leftY < 1) {
                    // Wholly inside a folded or scrolled-away part: nobody sees it.
                    continue;
                }

                if (!clip.scrollsX && (rect.right > viewportWidth + 1 || rect.left < -1)) {
                    add(
                        "control-offscreen",
                        "error",
                        control,
                        `left ${round(rect.left)}, right ${round(rect.right)}, viewport ${viewportWidth}`,
                    );
                } else if (clip.cutX > 1 || clip.cutY > 1.5) {
                    add(
                        "control-clipped",
                        "error",
                        control,
                        `its container cuts ${round(clip.cutX)} px of its width and ${round(clip.cutY)} px of its height`,
                    );
                }

                const isInlineLink =
                    control.tagName === "A" &&
                    style.display.startsWith("inline") &&
                    !style.display.includes("flex") &&
                    !style.display.includes("block");
                const isBoxInput = control instanceof HTMLInputElement && (control.type === "checkbox" || control.type === "radio");
                if (!isInlineLink && !isBoxInput && (rect.width < 23.5 || rect.height < 23.5)) {
                    add(
                        "target-small",
                        "note",
                        control,
                        `${round(rect.width)} × ${round(rect.height)} px (WCAG 2.5.8 asks 24 × 24 or the spacing)`,
                    );
                } else if (coarse && !isInlineLink && !isBoxInput && (rect.width < 43.5 || rect.height < 43.5)) {
                    // A finger is wider than a pointer: the list is for the eye, since a row of a menu or a chip may be
                    // lower on purpose.
                    add(
                        "target-touch",
                        "note",
                        control,
                        `${round(rect.width)} × ${round(rect.height)} px on a touch screen (44 × 44 is comfortable)`,
                    );
                }

                const isField =
                    control instanceof HTMLInputElement || control instanceof HTMLTextAreaElement || control instanceof HTMLSelectElement;
                if (!isField && !isInlineLink) {
                    for (const picture of control.querySelectorAll("svg, img")) {
                        const box = shownBox(picture, control);
                        if (
                            isShown(picture) &&
                            (box.left < rect.left - 1.5 ||
                                box.right > rect.right + 1.5 ||
                                box.top < rect.top - 1.5 ||
                                box.bottom > rect.bottom + 1.5)
                        ) {
                            add(
                                "icon-sticks-out",
                                "error",
                                control,
                                `the icon ${round(box.left)}…${round(box.right)} × ${round(box.top)}…${round(box.bottom)} leaves the control ${round(rect.left)}…${round(rect.right)} × ${round(rect.top)}…${round(rect.bottom)}`,
                            );
                        }
                    }

                    const text = textBox(control);
                    if (
                        text &&
                        (text.left < rect.left - 1.5 ||
                            text.right > rect.right + 1.5 ||
                            text.top < rect.top - 3 ||
                            text.bottom > rect.bottom + 3)
                    ) {
                        add(
                            "label-sticks-out",
                            "error",
                            control,
                            `the text ${round(text.left)}…${round(text.right)} × ${round(text.top)}…${round(text.bottom)} leaves the control ${round(rect.left)}…${round(rect.right)} × ${round(rect.top)}…${round(rect.bottom)}`,
                        );
                    }

                    for (const part of [control, ...control.querySelectorAll<HTMLElement>("*")]) {
                        const partStyle = part === control ? style : getComputedStyle(part);
                        if (
                            partStyle.textOverflow === "ellipsis" &&
                            partStyle.overflowX !== "visible" &&
                            part.scrollWidth > part.clientWidth + 1 &&
                            part.textContent?.trim() &&
                            isShown(part)
                        ) {
                            const titled = part.closest("[title]") !== null;
                            // A cell of a grid is one line by design: the grid puts the whole text into the title once
                            // the cell is pointed at or focused, and its column can be made wider.
                            const inGrid = part.closest("[data-grid-cell]") !== null;
                            const whole = titled
                                ? " (the whole text is in the title)"
                                : inGrid
                                  ? " (a cell of a grid: the title comes with the pointer)"
                                  : "";
                            add(
                                "label-ellipsized",
                                titled || inGrid ? "note" : "error",
                                control,
                                `«${brief(part.textContent)}» needs ${part.scrollWidth} px and has ${part.clientWidth}${whole}`,
                            );
                        }
                    }
                }

                const isTextInput = control instanceof HTMLInputElement && textTypes.has(control.type);
                if (!isTextInput && !(control instanceof HTMLTextAreaElement) && control.getAttribute("role") !== "combobox") {
                    continue;
                }

                const [padLeft, padRight] = [Number.parseFloat(style.paddingLeft) || 0, Number.parseFloat(style.paddingRight) || 0];
                const [edgeLeft, edgeRight] = [
                    Number.parseFloat(style.borderLeftWidth) || 0,
                    Number.parseFloat(style.borderRightWidth) || 0,
                ];
                const room = control.clientWidth - padLeft - padRight;
                if (isTextInput) {
                    if (!control.value && control.placeholder) {
                        const needed = widthOf(control.placeholder, getComputedStyle(control, "::placeholder"));
                        if (needed > room + 0.5) {
                            add(
                                "placeholder-clipped",
                                "error",
                                control,
                                `«${control.placeholder}» needs ${round(needed)} px and the field leaves ${round(room)}`,
                            );
                        }
                    } else if (control.value && control.type !== "password" && control.scrollWidth > control.clientWidth + 1) {
                        add(
                            "value-clipped",
                            control.value.length <= 12 ? "error" : "note",
                            control,
                            `«${brief(control.value)}» needs ${control.scrollWidth} px and the field has ${control.clientWidth}`,
                        );
                    }
                }

                if ((isTextInput || control instanceof HTMLTextAreaElement) && !control.disabled && !control.readOnly) {
                    const back = backdropOf(control);
                    if (control.placeholder && !control.value) {
                        const ratio = contrast(rgba(getComputedStyle(control, "::placeholder").color), back);
                        if (ratio < 4.5) {
                            add(
                                "placeholder-contrast",
                                "error",
                                control,
                                `the placeholder has a contrast of ${round(ratio)}:1 (4.5:1 is the least)`,
                            );
                        }
                    }

                    const ratio = contrast(rgba(style.color), back);
                    if (ratio < 4.5) {
                        add("text-contrast", "error", control, `the text has a contrast of ${round(ratio)}:1 (4.5:1 is the least)`);
                    }
                }

                // What stands in or beside the field: an icon, an icon button (clear, show the password, open the calendar).
                const wrapper = control.parentElement;
                const wrapperBox = wrapper?.getBoundingClientRect();
                if (
                    !wrapper ||
                    !wrapperBox ||
                    wrapper.children.length > 5 ||
                    wrapperBox.width > rect.width + 120 ||
                    control instanceof HTMLTextAreaElement
                ) {
                    continue;
                }

                const field = edgeLeft > 0 || !wrapper ? rect : wrapperBox;
                const [contentLeft, contentRight] = [rect.left + edgeLeft + padLeft, rect.right - edgeRight - padRight];
                for (const extra of wrapper.querySelectorAll<HTMLElement | SVGElement>("svg, button")) {
                    const isIconButton = extra.tagName === "BUTTON" && !extra.textContent?.trim();
                    if (
                        control.contains(extra) ||
                        !isShown(extra) ||
                        (extra.tagName !== "BUTTON" && extra.closest("button")) ||
                        (extra.tagName === "BUTTON" && !isIconButton)
                    ) {
                        continue;
                    }

                    // A mark inside the open list of the field (the check mark of the chosen option) stands in the list.
                    const panel = extra.closest("[role='listbox'], [role='menu'], [role='dialog'], [popover]");
                    if (panel && wrapper.contains(panel) && !panel.contains(control)) {
                        continue;
                    }

                    // An icon of the neighbouring field (the search beside a select in a toolbar) is not this field's.
                    let branch: Element = extra;
                    while (branch.parentElement && branch.parentElement !== wrapper) {
                        branch = branch.parentElement;
                    }

                    if (
                        branch !== extra &&
                        !branch.contains(control) &&
                        branch.querySelector("input, textarea, select, [role='combobox']")
                    ) {
                        continue;
                    }

                    // A note under the field that has words of its own (a proposal read from a file, with its button)
                    // keeps its icon beside those words, not in the field.
                    if (branch !== extra && !branch.contains(control) && (branch.textContent ?? "").trim() !== "") {
                        continue;
                    }

                    const box = extra.getBoundingClientRect();
                    const overlaps = box.left < field.right && box.right > field.left && box.top < field.bottom && box.bottom > field.top;
                    const centre = box.top + box.height / 2;
                    if (!overlaps) {
                        if (centre < field.top || centre > field.bottom) {
                            add(
                                "adornment-displaced",
                                "error",
                                control,
                                `${describe(extra)} stands at ${round(box.left)}, ${round(box.top)}, outside the field ${round(field.left)}…${round(field.right)} × ${round(field.top)}…${round(field.bottom)}`,
                            );
                        }

                        continue;
                    }

                    if (
                        box.left < field.left - 1 ||
                        box.right > field.right + 1 ||
                        box.top < field.top - 1 ||
                        box.bottom > field.bottom + 1
                    ) {
                        add(
                            "adornment-sticks-out",
                            "error",
                            control,
                            `${describe(extra)} ${round(box.left)}…${round(box.right)} × ${round(box.top)}…${round(box.bottom)} leaves the field ${round(field.left)}…${round(field.right)} × ${round(field.top)}…${round(field.bottom)}`,
                        );
                    }

                    if (Math.abs(centre - (field.top + field.height / 2)) > 1.5) {
                        add(
                            "adornment-off-centre",
                            "error",
                            control,
                            `${describe(extra)} is ${round(centre - (field.top + field.height / 2))} px off the middle of the field`,
                        );
                    }

                    const over = Math.min(box.right, contentRight) - Math.max(box.left, contentLeft);
                    if (extra.parentElement !== control && over > 1 && box.left >= rect.left && box.right <= rect.right) {
                        add(
                            "adornment-over-text",
                            "error",
                            control,
                            `${describe(extra)} lies over ${round(over)} px of the room for the text`,
                        );
                    }
                }
            }

            // Last, since it scrolls the page: what covers a control at its centre.
            for (const control of given.hitTest ? controls : []) {
                if (control.getAttribute("role") !== "option" && clipping(control).leftX >= 1 && clipping(control).leftY >= 1) {
                    control.scrollIntoView({ block: "center", inline: "nearest", behavior: "instant" });
                    const now = control.getBoundingClientRect();
                    const [x, y] = [Math.min(Math.max(now.left + now.width / 2, 0), viewportWidth - 1), now.top + now.height / 2];
                    const top = y >= 0 && y < viewportHeight ? document.elementFromPoint(x, y) : null;
                    if (top && !control.contains(top) && !top.contains(control) && top.closest("label") !== control.closest("label")) {
                        let floats = false;
                        for (let node: Element | null = top; node && !floats; node = node.parentElement) {
                            const position = getComputedStyle(node).position;
                            floats = position === "sticky" || position === "fixed";
                        }

                        if (!floats) {
                            add("control-covered", "error", control, `covered at its centre by ${describe(top)}`);
                        }
                    }
                }
            }

            // Texts that are cut, and containers that scroll sideways though they hold no table.
            for (const element of root.querySelectorAll<HTMLElement>("*")) {
                const style = getComputedStyle(element);
                if (style.overflowX === "visible" && style.overflowY === "visible") {
                    continue;
                }

                if (!isShown(element) || element.closest(controlSelector)) {
                    continue;
                }

                const widthOver = element.scrollWidth - element.clientWidth;
                const hasOwnText = [...element.childNodes].some((node) => node.nodeType === Node.TEXT_NODE && node.textContent?.trim());
                if ((style.overflowX === "auto" || style.overflowX === "scroll") && widthOver > 1) {
                    // A row of tabs may scroll: its fading edge says so (`Tabs`), and the current tab is brought into sight.
                    const isTabRow =
                        element.matches("nav") && style.maskImage !== "none" && element.querySelector("a[aria-current]") !== null;
                    // An editor's tools on a phone: a row or two that scroll, with a shadow at the side that hides tools (the
                    // covers over the shadows move with the tools: `background-attachment: local`).
                    const isToolRow = element.matches("[role='toolbar']") && style.backgroundAttachment.includes("local");
                    const expected =
                        isTabRow ||
                        isToolRow ||
                        element.querySelector("table, [role='table'], [role='grid'], pre, canvas") !== null ||
                        element.matches("pre, [role='tablist'], table");
                    add(
                        expected ? "scroller" : "unexpected-scroller",
                        expected ? "note" : "error",
                        element,
                        `scrolls sideways: ${element.scrollWidth} px in ${element.clientWidth}`,
                    );
                } else if (hasOwnText && widthOver > 1 && (style.overflowX === "hidden" || style.overflowX === "clip")) {
                    const ellipsis = style.textOverflow === "ellipsis";
                    const titled = element.closest("[title]") !== null;
                    add(
                        ellipsis ? "text-ellipsized" : "text-cut",
                        ellipsis ? "note" : "error",
                        element,
                        `«${brief(element.textContent)}» needs ${element.scrollWidth} px and has ${element.clientWidth}${titled ? " (the whole text is in the title)" : ""}`,
                    );
                } else if (
                    hasOwnText &&
                    element.scrollHeight > element.clientHeight + 2 &&
                    (style.overflowY === "hidden" || style.overflowY === "clip") &&
                    style.webkitLineClamp === "none"
                ) {
                    add(
                        "text-cut",
                        "error",
                        element,
                        `«${brief(element.textContent)}» needs ${element.scrollHeight} px of height and has ${element.clientHeight}`,
                    );
                }
            }
        }

        if (!given.root) {
            const scrolling = document.scrollingElement ?? document.documentElement;
            if (scrolling.scrollWidth > viewportWidth + 1) {
                let widest: Element = document.body;
                let edge = 0;
                for (const element of document.body.querySelectorAll("*")) {
                    const right = element.getBoundingClientRect().right;
                    if (right > edge && isShown(element) && !clipping(element).scrollsX) {
                        [widest, edge] = [element, right];
                    }
                }

                add(
                    "page-overflow",
                    "error",
                    widest,
                    `the page is ${scrolling.scrollWidth} px wide in a window of ${viewportWidth}; this element reaches ${round(edge)}`,
                );
            }

            if (viewportHeight < 600) {
                // A short window (a phone on its side): the bars that stay in place while the page scrolls must leave it room.
                window.scrollTo(0, Math.min(200, scrolling.scrollHeight - viewportHeight));
                let above = 0;
                let below = 0;
                let tallest: Element | null = null;
                const counted: Element[] = [];
                for (const element of document.body.querySelectorAll("*")) {
                    const position = getComputedStyle(element).position;
                    if (
                        (position !== "fixed" && position !== "sticky") ||
                        !isShown(element) ||
                        counted.some((bar) => bar.contains(element))
                    ) {
                        continue;
                    }

                    const rect = element.getBoundingClientRect();
                    const stuckAbove = rect.top <= 1 && rect.bottom > 0;
                    const stuckBelow = rect.bottom >= viewportHeight - 1 && rect.top < viewportHeight;
                    if (rect.width < viewportWidth * 0.5 || rect.height >= viewportHeight * 0.9 || stuckAbove === stuckBelow) {
                        continue;
                    }

                    counted.push(element);
                    const shown = Math.min(rect.bottom, viewportHeight) - Math.max(rect.top, 0);
                    above += stuckAbove ? shown : 0;
                    below += stuckBelow ? shown : 0;
                    tallest = tallest && tallest.getBoundingClientRect().height >= rect.height ? tallest : element;
                }

                if (tallest && above + below > viewportHeight * 0.4) {
                    add(
                        "bars-crowd",
                        "note",
                        tallest,
                        `the bars that stay in place take ${round(above)} px above and ${round(below)} px below of a window ${viewportHeight} px tall`,
                    );
                }
            }

            if (given.hitTest) {
                window.scrollTo(0, 0);
                for (const scroller of document.querySelectorAll("*")) {
                    if (scroller !== document.scrollingElement && (scroller.scrollTop > 0 || scroller.scrollLeft > 0)) {
                        // A row of tabs scrolled to a control at its end would be photographed without its first ones.
                        scroller.scrollTop = 0;
                        scroller.scrollLeft = 0;
                    }
                }
            }
        }

        return findings;
    }, options);
}

/**
 * Takes the outlines of `inspectLayout({ mark: true })` off again.
 * @param page The page.
 */
export async function clearMarks(page: Page): Promise<void> {
    await page.evaluate(() => {
        for (const element of document.querySelectorAll<HTMLElement>("[data-layout-marked]")) {
            element.style.outline = element.dataset["layoutMarked"] ?? "";
            delete element.dataset["layoutMarked"];
        }
    });
}

/**
 * Something that opens a panel or unfolds a part of the page when pressed.
 */
export interface LayoutTrigger {
    /** The number in `data-layout-trigger`, by which the page finds it again. */
    readonly id: number;
    /** What it is: the tag, the kind of popup and the name (the same for every row of a table). */
    readonly signature: string;
}

/**
 * Marks what opens something on the page — a button with a popup, a folded part, a closed `<details>` — and remembers
 * the panels already open, so `inspectOpened` tells the new ones.
 * @param page The page.
 * @param scope `main` for the page's own content, `shell` for the frame around it, or a selector of open panels.
 * @param from The first number to give.
 * @returns The triggers, one per signature.
 */
export async function markTriggers(page: Page, scope: string, from: number): Promise<LayoutTrigger[]> {
    return page.evaluate(
        ({ where, start }) => {
            const main = document.querySelector("#main");
            const panels = where === "main" || where === "shell" ? [] : [...document.querySelectorAll(where)];
            const found: LayoutTrigger[] = [];
            const signatures = new Set<string>();
            let next = start;
            for (const element of document.querySelectorAll<HTMLElement>(
                "[aria-haspopup]:not([aria-haspopup='false']), [aria-expanded='false'], details:not([open]) > summary, button[popovertarget]",
            )) {
                const inMain = main?.contains(element) ?? true;
                const inScope = where === "main" ? inMain : where === "shell" ? !inMain : panels.some((panel) => panel.contains(element));
                const rect = element.getBoundingClientRect();
                if (
                    !inScope ||
                    element.dataset["layoutTrigger"] !== undefined ||
                    !element.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true }) ||
                    rect.width < 2 ||
                    element.closest("[inert]") ||
                    element.matches(":disabled, [aria-disabled='true']")
                ) {
                    continue;
                }

                const name = (element.getAttribute("aria-label") ?? element.getAttribute("title") ?? element.textContent ?? "")
                    .replace(/\s+/g, " ")
                    .trim()
                    .slice(0, 40);
                const signature = `${element.tagName.toLowerCase()}|${element.getAttribute("aria-haspopup") ?? ""}|${name}`;
                if (signatures.has(signature)) {
                    continue;
                }

                signatures.add(signature);
                element.dataset["layoutTrigger"] = String(next);
                found.push({ id: next, signature });
                next += 1;
            }

            for (const panel of document.querySelectorAll<HTMLElement>(
                ":popover-open, dialog[open], [role='dialog'], [role='listbox'], [role='menu']",
            )) {
                if (panel.checkVisibility({ checkVisibilityCSS: true })) {
                    panel.dataset["layoutOld"] ??= "";
                } else {
                    delete panel.dataset["layoutOld"];
                }
            }

            return found;
        },
        { where: scope, start: from },
    );
}

/**
 * Marks the plain buttons of the page's content, so the sweep can press each and see what it opens: a dialog, a
 * question, a notice. Left out are the buttons `markTriggers` knows, those that send a form, and what only changes the
 * view of a list (tabs, sorting, paging, a filter that is on or off).
 * @param page The page.
 * @param from The first number to give.
 * @returns The buttons, one per name.
 */
export async function markButtons(page: Page, from: number): Promise<LayoutTrigger[]> {
    return page.evaluate((start) => {
        const main = document.querySelector("#main");
        const found: LayoutTrigger[] = [];
        const signatures = new Set<string>();
        let next = start;
        for (const element of main?.querySelectorAll<HTMLButtonElement>("button") ?? []) {
            const rect = element.getBoundingClientRect();
            if (
                element.dataset["layoutTrigger"] !== undefined ||
                element.type === "submit" ||
                element.matches(
                    "[aria-haspopup]:not([aria-haspopup='false']), [aria-expanded], [popovertarget], [aria-pressed], [role='tab'], [role='switch'], [role='checkbox'], [role='radio'], [role='option'], :disabled, [aria-disabled='true']",
                ) ||
                element.closest(
                    "[inert], nav, th, [role='tablist'], [role='radiogroup'], [role='listbox'], [role='menu'], [contenteditable='true']",
                ) ||
                !element.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true }) ||
                rect.width < 2
            ) {
                continue;
            }

            const name = (element.getAttribute("aria-label") ?? element.getAttribute("title") ?? element.textContent ?? "")
                .replace(/\s+/g, " ")
                .trim()
                .slice(0, 40);
            const signature = `button|press|${name}`;
            if (name === "" || signatures.has(signature)) {
                continue;
            }

            signatures.add(signature);
            element.dataset["layoutTrigger"] = String(next);
            found.push({ id: next, signature });
            next += 1;
        }

        for (const panel of document.querySelectorAll<HTMLElement>(
            ":popover-open, dialog[open], [role='dialog'], [role='listbox'], [role='menu']",
        )) {
            if (panel.checkVisibility({ checkVisibilityCSS: true })) {
                panel.dataset["layoutOld"] ??= "";
            } else {
                delete panel.dataset["layoutOld"];
            }
        }

        return found;
    }, from);
}

/**
 * What pressing a trigger did.
 */
export interface OpenedPanels {
    /** How many new panels are open (marked `data-layout-panel` with the given depth). */
    readonly panels: number;
    /** Whether the trigger unfolded a part of the page instead (`aria-expanded` turned true, a `<details>` opened). */
    readonly unfolded: boolean;
    /** What is wrong with where the panels stand. */
    readonly findings: LayoutFinding[];
}

/**
 * Looks at the panels a trigger opened: each lies wholly inside the window and, unless it is a modal dialog or a sheet
 * that fills the window, beside its trigger.
 * @param page The page.
 * @param trigger The trigger's number.
 * @param depth The depth to mark the panels with.
 * @returns The panels and the findings.
 */
export async function inspectOpened(page: Page, trigger: number, depth: number): Promise<OpenedPanels> {
    return page.evaluate(
        ({ id, level }) => {
            const findings: LayoutFinding[] = [];
            const opener = document.querySelector<HTMLElement>(`[data-layout-trigger="${id}"]`);
            // Without the room of the page's scrollbar, as in `inspectLayout`.
            const root = document.documentElement;
            const [width, height] = [Math.min(root.clientWidth, root.getBoundingClientRect().width), window.innerHeight];
            const round = (value: number): number => Math.round(value * 10) / 10;
            const candidates = [
                ...document.querySelectorAll<HTMLElement>(":popover-open, dialog[open], [role='dialog'], [role='listbox'], [role='menu']"),
            ].filter(
                (panel) =>
                    panel.dataset["layoutOld"] === undefined &&
                    panel.dataset["layoutPanel"] === undefined &&
                    panel.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true }) &&
                    !(opener && panel.contains(opener)),
            );
            const panels = candidates.filter((panel) => !candidates.some((other) => other !== panel && other.contains(panel)));
            for (const panel of panels) {
                panel.dataset["layoutPanel"] = String(level);
                const box = panel.getBoundingClientRect();
                const name = `${panel.tagName.toLowerCase()}[${panel.getAttribute("role") ?? ""}] «${(panel.getAttribute("aria-label") ?? panel.querySelector("h1, h2, h3")?.textContent ?? "").trim().slice(0, 60)}» opened by «${(opener?.getAttribute("aria-label") ?? opener?.textContent ?? "").replace(/\s+/g, " ").trim().slice(0, 40)}»`;
                const place: [number, number, number, number] = [
                    Math.round(box.left + window.scrollX),
                    Math.round(box.top + window.scrollY),
                    Math.round(box.width),
                    Math.round(box.height),
                ];
                if (box.left < -1 || box.top < -1 || box.right > width + 1 || box.bottom > height + 1) {
                    findings.push({
                        kind: "popover-outside-viewport",
                        severity: "error",
                        element: name,
                        detail: `the panel ${round(box.left)}…${round(box.right)} × ${round(box.top)}…${round(box.bottom)} leaves the window ${width} × ${height}`,
                        box: place,
                    });
                }

                // A window of its own, a drawer along a whole side of the window or the notices stand where they stand, not
                // by what opened them.
                const drawer = box.top <= 1 && box.bottom >= height - 1;
                const modal =
                    drawer ||
                    panel.matches("dialog, [aria-modal='true']") ||
                    panel.querySelector("[data-tone]") !== null ||
                    (box.width > width * 0.8 && box.height > height * 0.6);
                if (!modal && opener) {
                    // The field a trigger belongs to (the calendar opens under its whole field, not under the button).
                    const anchors = [opener.getBoundingClientRect(), opener.parentElement?.getBoundingClientRect()].filter(
                        (rect) => rect !== undefined,
                    );
                    const gap = Math.min(
                        ...anchors.map((anchor) =>
                            Math.max(
                                Math.max(anchor.left - box.right, box.left - anchor.right, 0),
                                Math.max(anchor.top - box.bottom, box.top - anchor.bottom, 0),
                            ),
                        ),
                    );
                    // Distances grow with the root font size (16 px up to 1280 px, 20 px at 2560 px).
                    if (gap > 2 * Number.parseFloat(getComputedStyle(document.documentElement).fontSize)) {
                        findings.push({
                            kind: "popover-detached",
                            severity: "error",
                            element: name,
                            detail: `the panel stands ${round(gap)} px away from what opened it`,
                            box: place,
                        });
                    }

                    const own = opener.getBoundingClientRect();
                    const covered =
                        Math.max(0, Math.min(box.right, own.right) - Math.max(box.left, own.left)) *
                        Math.max(0, Math.min(box.bottom, own.bottom) - Math.max(box.top, own.top));
                    if (covered > own.width * own.height * 0.25) {
                        findings.push({
                            kind: "popover-covers-trigger",
                            severity: "note",
                            element: name,
                            detail: `the panel covers ${Math.round((covered / (own.width * own.height)) * 100)} % of what opened it`,
                            box: place,
                        });
                    }
                }
            }

            const unfolded =
                panels.length === 0 && (opener?.getAttribute("aria-expanded") === "true" || opener?.closest("details")?.open === true);
            return { panels: panels.length, unfolded, findings };
        },
        { id: trigger, level: depth },
    );
}

/**
 * Forgets the marks of `markTriggers` and `inspectOpened` (the panels of a depth, or everything).
 * @param page The page.
 * @param depth The depth whose panels to forget; every mark when left out.
 */
export async function forgetMarks(page: Page, depth?: number): Promise<void> {
    await page.evaluate((level) => {
        for (const element of document.querySelectorAll<HTMLElement>("[data-layout-panel]")) {
            if (level === undefined || element.dataset["layoutPanel"] === String(level)) {
                delete element.dataset["layoutPanel"];
            }
        }

        if (level === undefined) {
            for (const element of document.querySelectorAll<HTMLElement>("[data-layout-trigger], [data-layout-old]")) {
                delete element.dataset["layoutTrigger"];
                delete element.dataset["layoutOld"];
            }
        }
    }, depth);
}

/**
 * Waits until the page stopped loading and laid itself out: the window's width in its styles, no busy region in sight,
 * the fonts in, two frames drawn.
 * @param page The page.
 */
export async function settle(page: Page): Promise<void> {
    // A window that has just changed its width: on a busy machine the styles follow a moment later, and a page measured
    // in between has the sizes of the width before (a 2560 px layout in a window of 320).
    await page
        .waitForFunction(
            () => {
                const probe = document.createElement("div");
                probe.style.cssText = "position:fixed;top:0;left:0;width:100vw;height:0;visibility:hidden;pointer-events:none";
                document.documentElement.append(probe);
                const styled = probe.getBoundingClientRect().width;
                probe.remove();
                return Math.abs(styled - window.innerWidth) < 1 && window.matchMedia(`(width: ${window.innerWidth}px)`).matches;
            },
            undefined,
            { timeout: 5000 },
        )
        .catch(() => undefined);
    await page
        .waitForFunction(
            () => ![...document.querySelectorAll("[aria-busy='true']")].some((busy) => busy.checkVisibility({ checkVisibilityCSS: true })),
            undefined,
            { timeout: 8000 },
        )
        .catch(() => undefined);
    // The menu that folds or unfolds (data-sidebar-moves) and whatever still moves in it: a label measured on its way is
    // cut by the edge of the panel (review R17-03). An animation without an end (a spinner) is not waited for.
    await page
        .waitForFunction(
            () => {
                if (document.documentElement.hasAttribute("data-sidebar-moves")) {
                    return false;
                }

                const sidebar = document.getElementById("app-sidebar");
                const moving = [...(sidebar?.getAnimations({ subtree: true }) ?? []), ...(sidebar?.parentElement?.getAnimations() ?? [])];
                return moving.every(
                    (animation) => animation.playState !== "running" || animation.effect?.getComputedTiming().endTime === Infinity,
                );
            },
            undefined,
            { timeout: 3000 },
        )
        .catch(() => undefined);
    await page.evaluate(async () => {
        await document.fonts.ready;
        await new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve)));
    });
}

/**
 * What the sizes of a page hang on, for a finding nobody can explain from its numbers alone: the root font size, the
 * window, and the width of the menu with the state it is in.
 * @param page The page.
 * @returns The facts in one line.
 */
export async function layoutFacts(page: Page): Promise<string> {
    return page.evaluate(() => {
        const root = document.documentElement;
        const sidebar = document.getElementById("app-sidebar");
        const menu = sidebar
            ? `, menu ${sidebar.getBoundingClientRect().width.toFixed(1)}px ${root.getAttribute("data-sidebar") ?? "expanded"}`
            : "";
        const moves = root.hasAttribute("data-sidebar-moves") ? ", the menu is moving" : "";
        const fonts = [...document.fonts].filter((font) => font.status !== "loaded").length;
        return `root font ${getComputedStyle(root).fontSize}, window ${window.innerWidth}x${window.innerHeight} at ${window.devicePixelRatio}${menu}${moves}, ${fonts} fonts not loaded`;
    });
}
