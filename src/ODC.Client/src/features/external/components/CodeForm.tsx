import { useLingui } from "@lingui/react/macro";
import { ArrowRight } from "lucide-react";
import { useState } from "react";
import { describeError } from "@/shared/api/problem";
import layout from "@/shared/styles/layout.module.css";
import { Button } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { Field } from "@/shared/ui/Field";
import { TextInput } from "@/shared/ui/TextInput";
import { externalSigningApi } from "@/features/external/api/externalSigningApi";
import { codeMaxLength } from "@/features/external/lib/invitationCode";

/**
 * Props of {@link CodeForm}.
 */
export interface CodeFormProps {
    /** The code the letter's button brought, or an empty text. */
    readonly initial: string;
    /** Called once the server opened the visit. */
    readonly onEntered: () => Promise<void>;
}

/**
 * Asks for the code of the letter. One that came with the address is only filled in: the person sends it, so a mail
 * program that opens the links of a letter by itself opens nothing.
 * @param props The props.
 * @returns The form.
 */
export function CodeForm({ initial, onEntered }: CodeFormProps) {
    const { t } = useLingui();
    const [code, setCode] = useState(initial);
    const [problem, setProblem] = useState<string>();
    const [busy, setBusy] = useState(false);

    /**
     * Sends the code.
     */
    async function enter(): Promise<void> {
        const typed = code.trim();
        if (!typed) {
            setProblem(t`Введіть код із листа.`);
            return;
        }

        setBusy(true);
        setProblem(undefined);
        try {
            await externalSigningApi.enter(typed);
            await onEntered();
        } catch (failure) {
            setProblem(describeError(failure, t`Не вдалося перевірити код. Спробуйте ще раз.`));
        } finally {
            setBusy(false);
        }
    }

    return (
        <Card>
            <form
                className={layout.stack}
                noValidate
                onSubmit={(event) => {
                    event.preventDefault();
                    void enter();
                }}
            >
                <Field
                    label={t`Код запрошення`}
                    hint={t`Він є в листі. Великі й малі літери та пробіли не мають значення.`}
                    error={problem}
                >
                    {(control) => (
                        <TextInput
                            {...control}
                            value={code}
                            maxLength={codeMaxLength}
                            autoComplete="off"
                            autoCapitalize="characters"
                            spellCheck={false}
                            onChange={(event) => {
                                setCode(event.target.value);
                                setProblem(undefined);
                            }}
                        />
                    )}
                </Field>
                <div>
                    <Button type="submit" iconEnd={ArrowRight} busy={busy}>
                        {t`Продовжити`}
                    </Button>
                </div>
            </form>
        </Card>
    );
}
