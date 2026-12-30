import { TableKit } from "@tiptap/extension-table";
import { TextAlign } from "@tiptap/extension-text-align";
import { CharacterCount, Placeholder } from "@tiptap/extensions";
import { EditorContent, useEditor, useEditorState, type Editor } from "@tiptap/react";
import { StarterKit } from "@tiptap/starter-kit";
import { useLingui } from "@lingui/react/macro";
import {
    AlignCenter,
    AlignJustify,
    AlignLeft,
    AlignRight,
    Bold,
    Heading1,
    Heading2,
    Heading3,
    Italic,
    List,
    ListOrdered,
    Minus,
    Pilcrow,
    Plus,
    Redo2,
    ScrollText,
    Table,
    Trash2,
    Underline,
    Undo2,
    type LucideIcon,
} from "lucide-react";
import type { Ref } from "react";
import { insideQuotes } from "@/shared/lib/quotes";
import { Button } from "@/shared/ui/Button";
import { Icon } from "@/shared/ui/Icon";
import { useDeferredText, type DeferredTextHandle } from "@/features/documents/hooks/useDeferredText";
import styles from "./DocumentTextEditor.module.css";

/** The maximum number of text characters (the server limits the markup to 200 KB). */
const textLimit = 50_000;

/**
 * Props of {@link Tool}.
 */
interface ToolProps {
    /** The icon. */
    readonly icon: LucideIcon;
    /** The name (tooltip and accessible name). */
    readonly name: string;
    /** The command. */
    readonly run: () => void;
    /** Whether the format is active at the cursor. */
    readonly pressed?: boolean;
    /** Whether the command is unavailable. */
    readonly disabled?: boolean;
}

/**
 * A toolbar button of the editor.
 * @param props The props.
 * @returns The button.
 */
function Tool({ icon, name, run, pressed, disabled }: ToolProps) {
    return (
        <button
            type="button"
            className={styles.tool}
            title={name}
            aria-label={name}
            aria-pressed={pressed}
            disabled={disabled}
            // Keeps the editor selection: a mouse press would otherwise move the focus to the toolbar first.
            onMouseDown={(event) => event.preventDefault()}
            onClick={run}
        >
            <Icon icon={icon} />
        </button>
    );
}

/**
 * A ready-made text an empty document may begin with.
 */
export interface StarterText {
    /** The HTML, in the formats of the editor. */
    readonly html: string;
    /** The type of documents it is for. */
    readonly typeName: string;
}

/**
 * Props of {@link DocumentTextEditor}.
 */
export interface DocumentTextEditorProps {
    /** The starting HTML. */
    readonly initialHtml: string;
    /** Called with the HTML ("" when empty): at once as a change begins, then when the typing rests or the focus leaves. */
    readonly onChange: (html: string) => void;
    /** Gives the form what was typed and not told yet. */
    readonly textRef?: Ref<DeferredTextHandle>;
    /** The accessible name of the text area. */
    readonly label: string;
    /** The placeholder of an empty text. */
    readonly placeholder: string;
    /** The text to offer while nothing is written; null or none: nothing is offered. */
    readonly starter?: StarterText | null;
    /** Marks the text as invalid. */
    readonly invalid?: boolean;
}

/**
 * The editor of a document written in the cabinet (Tiptap): paragraphs, three headings, bold, italic, underline, lists,
 * alignment and simple tables — only what the server's PDF writer draws, so a pasted link, picture or colour goes away here
 * and not in the finished file. The server sanitizes the HTML again.
 * @param props The props.
 * @returns The editor.
 */
export function DocumentTextEditor({ initialHtml, onChange, textRef, label, placeholder, starter, invalid }: DocumentTextEditorProps) {
    const { t } = useLingui();
    const text = useDeferredText(onChange, textRef);
    const editor = useEditor({
        content: initialHtml,
        immediatelyRender: true,
        // The CSP forbids inline <style>: the base styles are in shared/styles/global.module.css.
        injectCSS: false,
        extensions: [
            StarterKit.configure({
                heading: { levels: [1, 2, 3] },
                blockquote: false,
                code: false,
                codeBlock: false,
                horizontalRule: false,
                link: false,
                strike: false,
            }),
            TextAlign.configure({ types: ["heading", "paragraph"] }),
            TableKit.configure({ table: { resizable: false } }),
            Placeholder.configure({ placeholder }),
            CharacterCount.configure({ limit: textLimit }),
        ],
        editorProps: {
            attributes: {
                class: styles.sheet ?? "",
                spellcheck: "true",
                "aria-label": label,
                role: "textbox",
                "aria-multiline": "true",
            },
        },
        onUpdate: ({ editor: current }) => text.changed(() => (current.isEmpty ? "" : current.getHTML())),
        onBlur: () => text.settle(),
    });

    const state = useEditorState({
        editor,
        selector: ({ editor: current }: { editor: Editor }) => ({
            paragraph: current.isActive("paragraph"),
            h1: current.isActive("heading", { level: 1 }),
            h2: current.isActive("heading", { level: 2 }),
            h3: current.isActive("heading", { level: 3 }),
            bold: current.isActive("bold"),
            italic: current.isActive("italic"),
            underline: current.isActive("underline"),
            bulletList: current.isActive("bulletList"),
            orderedList: current.isActive("orderedList"),
            alignLeft: current.isActive({ textAlign: "left" }),
            alignCenter: current.isActive({ textAlign: "center" }),
            alignRight: current.isActive({ textAlign: "right" }),
            alignJustify: current.isActive({ textAlign: "justify" }),
            table: current.isActive("table"),
            empty: current.isEmpty,
            canUndo: current.can().undo(),
            canRedo: current.can().redo(),
            characters: current.storage.characterCount.characters(),
        }),
    });

    const chain = () => editor.chain().focus();
    const characters = state.characters;

    return (
        <div className={styles.editor} data-invalid={invalid || undefined}>
            <div className={styles.toolbar} role="toolbar" aria-label={t`Форматування тексту`}>
                <div className={styles.group}>
                    <Tool icon={Pilcrow} name={t`Звичайний текст`} pressed={state.paragraph} run={() => chain().setParagraph().run()} />
                    <Tool
                        icon={Heading1}
                        name={t({ message: "Заголовок", context: "editor" })}
                        pressed={state.h1}
                        run={() => chain().toggleHeading({ level: 1 }).run()}
                    />
                    <Tool icon={Heading2} name={t`Підзаголовок`} pressed={state.h2} run={() => chain().toggleHeading({ level: 2 }).run()} />
                    <Tool
                        icon={Heading3}
                        name={t`Малий заголовок`}
                        pressed={state.h3}
                        run={() => chain().toggleHeading({ level: 3 }).run()}
                    />
                </div>
                <div className={styles.group}>
                    <Tool icon={Bold} name={t`Жирний (Ctrl+B)`} pressed={state.bold} run={() => chain().toggleBold().run()} />
                    <Tool icon={Italic} name={t`Курсив (Ctrl+I)`} pressed={state.italic} run={() => chain().toggleItalic().run()} />
                    <Tool
                        icon={Underline}
                        name={t`Підкреслений (Ctrl+U)`}
                        pressed={state.underline}
                        run={() => chain().toggleUnderline().run()}
                    />
                </div>
                <div className={styles.group}>
                    <Tool icon={List} name={t`Маркований список`} pressed={state.bulletList} run={() => chain().toggleBulletList().run()} />
                    <Tool
                        icon={ListOrdered}
                        name={t`Нумерований список`}
                        pressed={state.orderedList}
                        run={() => chain().toggleOrderedList().run()}
                    />
                </div>
                <div className={styles.group}>
                    <Tool
                        icon={AlignLeft}
                        name={t`За лівим краєм`}
                        pressed={state.alignLeft}
                        run={() => chain().setTextAlign("left").run()}
                    />
                    <Tool
                        icon={AlignCenter}
                        name={t`За центром`}
                        pressed={state.alignCenter}
                        run={() => chain().setTextAlign("center").run()}
                    />
                    <Tool
                        icon={AlignRight}
                        name={t`За правим краєм`}
                        pressed={state.alignRight}
                        run={() => chain().setTextAlign("right").run()}
                    />
                    <Tool
                        icon={AlignJustify}
                        name={t`За шириною`}
                        pressed={state.alignJustify}
                        run={() => chain().setTextAlign("justify").run()}
                    />
                </div>
                <div className={styles.group}>
                    <Tool icon={Table} name={t`Таблиця`} run={() => chain().insertTable({ rows: 3, cols: 3, withHeaderRow: true }).run()} />
                </div>
                <div className={[styles.group, styles.end].join(" ")}>
                    <Tool icon={Undo2} name={t`Скасувати (Ctrl+Z)`} disabled={!state.canUndo} run={() => chain().undo().run()} />
                    <Tool icon={Redo2} name={t`Повторити (Ctrl+Shift+Z)`} disabled={!state.canRedo} run={() => chain().redo().run()} />
                </div>
            </div>

            {state.table && (
                <div className={styles.tools}>
                    <span className={styles.toolsLabel}>{t`Таблиця:`}</span>
                    <Button variant="ghost" icon={Plus} aria-label={t`Додати рядок`} onClick={() => chain().addRowAfter().run()}>
                        {t`Рядок`}
                    </Button>
                    <Button variant="ghost" icon={Plus} aria-label={t`Додати стовпець`} onClick={() => chain().addColumnAfter().run()}>
                        {t`Стовпець`}
                    </Button>
                    <Button variant="ghost" icon={Minus} aria-label={t`Видалити рядок`} onClick={() => chain().deleteRow().run()}>
                        {t`Рядок`}
                    </Button>
                    <Button variant="ghost" icon={Minus} aria-label={t`Видалити стовпець`} onClick={() => chain().deleteColumn().run()}>
                        {t`Стовпець`}
                    </Button>
                    <Button variant="ghost" icon={Trash2} onClick={() => chain().deleteTable().run()}>
                        {t`Видалити таблицю`}
                    </Button>
                </div>
            )}

            {starter && state.empty && (
                <div className={styles.tools}>
                    <span className={styles.toolsLabel}>{t`Є готовий початок для виду «${insideQuotes(starter.typeName)}»`}</span>
                    {/* One step of the history: an undo brings the empty text back. */}
                    <Button
                        variant="ghost"
                        icon={ScrollText}
                        onClick={() => editor.chain().setContent(starter.html, { emitUpdate: true }).focus("start").run()}
                    >
                        {t`Почати із заготовки`}
                    </Button>
                </div>
            )}

            <EditorContent editor={editor} className={styles.content} />

            <div className={styles.footer}>{t`${characters} / ${textLimit} символів`}</div>
        </div>
    );
}
