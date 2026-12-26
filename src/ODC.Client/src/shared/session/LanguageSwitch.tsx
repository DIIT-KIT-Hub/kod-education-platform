import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import { localeNames, locales } from "@/shared/i18n/i18n";
import { Button } from "@/shared/ui/Button";
import { toast } from "@/shared/ui/Toast";
import { changeLanguage } from "./language";
import styles from "./LanguageSwitch.module.css";

/**
 * The language of a page anybody may open (in the cabinet it is chosen in the profile): a quiet button that names the other
 * language in that language. The page stays where it is, with its address, its fragment and what was typed.
 * @returns The switch.
 */
export function LanguageSwitch() {
    const { i18n, t } = useLingui();
    const queryClient = useQueryClient();
    const [busy, setBusy] = useState(false);
    const other = locales.find((locale) => locale !== i18n.locale) ?? locales[0];

    /**
     * Changes the language to the other one.
     */
    async function change(): Promise<void> {
        setBusy(true);
        try {
            await changeLanguage(queryClient, other);
        } catch (failure) {
            toast(describeError(failure, t`Не вдалося змінити мову.`), { tone: "error" });
        } finally {
            setBusy(false);
        }
    }

    return (
        <div className={styles.switch} role="group" aria-label={t`Мова інтерфейсу`}>
            <Button className={styles.button} variant="ghost" size="sm" lang={other} busy={busy} onClick={() => void change()}>
                {localeNames[other]}
            </Button>
        </div>
    );
}
