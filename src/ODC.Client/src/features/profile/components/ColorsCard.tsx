import type { MessageDescriptor } from "@lingui/core";
import { msg } from "@lingui/core/macro";
import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { Save } from "lucide-react";
import { useEffect, useState, type SyntheticEvent } from "react";
import { describeError } from "@/shared/api/problem";
import { previewColors } from "@/shared/lib/interfaceColors";
import {
    defaultPalettes,
    isColor,
    paletteProblems,
    samePalette,
    type Palette,
    type PaletteColor,
    type PaletteProblem,
} from "@/shared/lib/palette";
import { useTheme } from "@/shared/lib/preferences";
import type { Theme } from "@/shared/lib/theme";
import { reloadAuthContext, useCurrentUser } from "@/shared/session/session";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { toast } from "@/shared/ui/Toast";
import { profileApi } from "@/features/profile/api/profileApi";
import { palettePresets } from "@/features/profile/lib/palettes";
import styles from "./ColorsCard.module.css";

/**
 * The colours in the order of the form, with their names.
 */
const colorNames: readonly (readonly [PaletteColor, MessageDescriptor])[] = [
    ["accent", msg`Основний колір`],
    ["background", msg`Тло сторінки`],
    ["surface", msg`Тло карток`],
    ["text", msg`Колір тексту`],
];

/**
 * What is wrong with a colour.
 */
const problemTexts: Readonly<Record<PaletteProblem, MessageDescriptor>> = {
    format: msg`Вкажіть колір у форматі #RRGGBB, наприклад #1f6feb.`,
    text: msg`Текст цього кольору погано видно на тлі. Оберіть контрастніший.`,
    accent: msg`Кнопки цього кольору погано видно на тлі. Оберіть контрастніший.`,
};

/**
 * Completes a typed colour: a code pasted without its "#" gets one.
 * @param value The typed text.
 * @returns The colour, or the text as it is.
 */
function completeColor(value: string): string {
    const typed = value.trim();
    return isColor(`#${typed}`) ? `#${typed}` : typed;
}

/**
 * The person's own colours: a ready set or four colours for the theme in use. They are shown at once, kept in the profile
 * when saved (so they follow the person to every device) and given up when the page is left without saving.
 * @returns The card.
 */
export function ColorsCard() {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const { colors } = useCurrentUser();
    const theme = useTheme();
    const [drafts, setDrafts] = useState<Partial<Record<Theme, Palette>>>({});
    const [busy, setBusy] = useState(false);

    const saved = colors[theme] ?? defaultPalettes[theme];
    const draft = drafts[theme];
    const palette = draft ?? saved;
    const problems = paletteProblems(palette);
    const isSound = Object.keys(problems).length === 0;
    const isChanged = draft !== undefined && !samePalette(draft, saved);

    useEffect(() => {
        if (!draft) {
            previewColors(theme, null);
        } else if (Object.keys(paletteProblems(draft)).length === 0) {
            // A colour half typed or hard to see leaves the last good ones on the page.
            previewColors(theme, draft);
        }
    }, [theme, draft]);

    useEffect(() => () => previewColors("light", null), []);

    /**
     * Keeps the unsaved colours of the theme in use.
     * @param next The colours; undefined gives them up.
     */
    function edit(next: Palette | undefined): void {
        setDrafts((current) => ({ ...current, [theme]: next }));
    }

    /**
     * Saves the colours of the theme in use; the other theme keeps what is saved. The cabinet's own colours are kept as no
     * choice, so they follow its design.
     * @param event The submit event.
     */
    async function save(event: SyntheticEvent): Promise<void> {
        event.preventDefault();
        if (!isChanged || !isSound) {
            return;
        }

        setBusy(true);
        try {
            await profileApi.colors({ ...colors, [theme]: samePalette(palette, defaultPalettes[theme]) ? null : palette });
            await reloadAuthContext(queryClient);
            edit(undefined);
            toast(t`Кольори збережено.`);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося зберегти кольори.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <Card title={t`Кольори`} subtitle={theme === "dark" ? t`Для темної теми` : t`Для світлої теми`}>
            <form className={layout.stackLg} noValidate onSubmit={(event) => void save(event)}>
                <div className={styles.presets} role="group" aria-label={t`Готові набори кольорів`}>
                    {palettePresets.map((preset) => {
                        const option = preset.palettes[theme];
                        return (
                            <button
                                key={preset.id}
                                type="button"
                                className={styles.preset}
                                aria-pressed={samePalette(palette, option)}
                                disabled={busy}
                                onClick={() => edit(option)}
                            >
                                <svg className={styles.swatch} viewBox="0 0 48 32" aria-hidden="true">
                                    <rect width="48" height="32" fill={option.background} />
                                    <rect x="8" y="8" width="40" height="24" rx="4" fill={option.surface} />
                                    <rect x="14" y="14" width="18" height="3" rx="1.5" fill={option.text} />
                                    <rect x="14" y="21" width="14" height="6" rx="3" fill={option.accent} />
                                </svg>
                                {t(preset.name)}
                            </button>
                        );
                    })}
                </div>
                <div className={styles.colors}>
                    {colorNames.map(([color, descriptor]) => {
                        const name = t(descriptor);
                        const problem = problems[color];
                        return (
                            <Field key={color} label={name} error={problem && t(problemTexts[problem])}>
                                {(ids) => (
                                    <div className={styles.color}>
                                        <input
                                            type="color"
                                            className={styles.picker}
                                            aria-label={t`Палітра: ${name}`}
                                            value={(isColor(palette[color]) ? palette : saved)[color].toLowerCase()}
                                            disabled={busy}
                                            onChange={(event) => edit({ ...palette, [color]: event.target.value })}
                                        />
                                        <TextInput
                                            {...ids}
                                            value={palette[color]}
                                            maxLength={7}
                                            spellCheck={false}
                                            autoComplete="off"
                                            disabled={busy}
                                            onChange={(event) => edit({ ...palette, [color]: completeColor(event.target.value) })}
                                        />
                                    </div>
                                )}
                            </Field>
                        );
                    })}
                </div>
                <div className={layout.cluster}>
                    <Button type="submit" variant="secondary" icon={Save} busy={busy} disabled={!isChanged || !isSound}>
                        {t`Зберегти кольори`}
                    </Button>
                    {isChanged && (
                        <Button variant="ghost" disabled={busy} onClick={() => edit(undefined)}>
                            {t`Скасувати`}
                        </Button>
                    )}
                </div>
            </form>
            <p className={[layout.textSm, layout.muted].join(" ")}>
                {t`Зміни видно одразу. Збережені кольори діють на всіх Ваших пристроях; у кожної теми вони свої.`}
            </p>
        </Card>
    );
}
