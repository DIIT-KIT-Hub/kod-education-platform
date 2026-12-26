import { useLingui } from "@lingui/react/macro";
import { RefreshCw } from "lucide-react";
import { useState } from "react";
import { finallyDo } from "@/shared/lib/finallyDo";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { Button } from "@/shared/ui/Button";
import { confirm } from "@/shared/ui/ConfirmHost";

/**
 * Props of {@link StaleChange}.
 */
export interface StaleChangeProps {
    /** What was changed elsewhere, as a sentence. */
    readonly title: string;
    /** Loads what is saved now in place of the form. */
    readonly onLoad: () => Promise<void>;
}

/**
 * Says that a form was not saved because what it changes was changed elsewhere meanwhile. The form keeps what was entered;
 * the newer version takes its place only once the person agrees to lose that.
 * @param props The props.
 * @returns The explanation with its way on.
 */
export function StaleChange({ title, onLoad }: StaleChangeProps) {
    const { t } = useLingui();
    const [loading, setLoading] = useState(false);

    /**
     * Asks and loads the newer version.
     */
    async function load(): Promise<void> {
        const agreed = await confirm({
            title: t`Завантажити актуальну версію?`,
            text: t`Зміни, які Ви щойно внесли, буде втрачено.`,
            confirmText: t`Завантажити актуальну версію`,
            danger: true,
        });
        if (agreed) {
            setLoading(true);
            await finallyDo(onLoad, () => setLoading(false));
        }
    }

    return (
        <Alert tone="danger" title={title}>
            <div className={layout.stackSm}>
                <p>
                    {t`Ваші зміни не збережено, але вони лишаються у формі. Скопіюйте потрібне, завантажте актуальну версію і внесіть зміни до неї.`}
                </p>
                <div>
                    <Button variant="secondary" size="sm" icon={RefreshCw} busy={loading} onClick={() => void load()}>
                        {t`Завантажити актуальну версію`}
                    </Button>
                </div>
            </div>
        </Alert>
    );
}
