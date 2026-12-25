import { useLingui } from "@lingui/react/macro";
import { useId } from "react";
import { CopyButton } from "@/shared/ui/CopyButton";
import { mcpConfiguration } from "@/features/integrations/lib/mcp";
import styles from "./McpSetup.module.css";

/**
 * Props of {@link McpSetup}.
 */
export interface McpSetupProps {
    /** The new API key. */
    readonly token: string;
}

/**
 * How to connect an AI assistant with a new key: the settings to copy, shown only while the key is.
 * @param props The props.
 * @returns The section.
 */
export function McpSetup({ token }: McpSetupProps) {
    const { t } = useLingui();
    const titleId = useId();
    const configuration = mcpConfiguration(window.location.origin, token);
    return (
        <section className={styles.setup} aria-labelledby={titleId}>
            <h3 id={titleId} className={styles.title}>
                {t`Налаштування для ШІ-асистента`}
            </h3>
            <p className={styles.text}>
                {t`Додайте цей фрагмент до налаштувань MCP свого асистента. У ньому вже є ключ, тож зберігайте його так само обережно.`}
            </p>
            <pre className={styles.snippet}>{configuration}</pre>
            <CopyButton value={configuration}>{t`Скопіювати налаштування`}</CopyButton>
        </section>
    );
}
