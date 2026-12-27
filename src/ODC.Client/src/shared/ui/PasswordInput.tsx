import { useLingui } from "@lingui/react/macro";
import { Eye, EyeOff } from "lucide-react";
import { useState } from "react";
import { bareInput, InputShell, ShellAction } from "./InputShell";
import styles from "./PasswordInput.module.css";
import type { TextInputProps } from "./TextInput";

/**
 * A password input with a show / hide button inside its frame.
 * @param props The input props.
 * @returns The input.
 */
export function PasswordInput({ compact, className, ...rest }: Omit<TextInputProps, "type">) {
    const { t } = useLingui();
    const [visible, setVisible] = useState(false);

    return (
        <InputShell
            className={styles.password}
            compact={compact}
            trailing={
                <ShellAction
                    icon={visible ? EyeOff : Eye}
                    label={visible ? t`Сховати пароль` : t`Показати пароль`}
                    iconClassName={visible ? styles.pop : undefined}
                    aria-pressed={visible}
                    onClick={() => setVisible(!visible)}
                />
            }
        >
            <input
                autoCapitalize="none"
                autoCorrect="off"
                spellCheck={false}
                {...rest}
                type={visible ? "text" : "password"}
                className={[bareInput, className].filter(Boolean).join(" ")}
            />
        </InputShell>
    );
}
