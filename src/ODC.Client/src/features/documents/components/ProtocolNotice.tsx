import { useLingui } from "@lingui/react/macro";
import { Link2 } from "lucide-react";
import { Link } from "react-router";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import type { ProtocolStart } from "@/features/documents/hooks/useProtocolStart";

/**
 * Tells the author of a protocol of disagreements what the form took from the contract and that the document will be linked to it.
 * @param props The contract with what it brought.
 * @returns The notice.
 */
export function ProtocolNotice({ protocol }: { readonly protocol: ProtocolStart }) {
    const { t } = useLingui();
    const title = insideQuotes(protocol.contractTitle);
    return (
        <Alert
            tone="outline"
            icon={Link2}
            title={protocol.kind === "DisagreementsTo" ? t`Протокол розбіжностей до договору` : t`Протокол узгодження розбіжностей до договору`}
        >
            <div className={layout.stackSm}>
                <p>{t`Після збереження документ буде пов'язано з договором «${title}». Контрагентів і маршрут узято з нього: перевірте їх і додайте файл.`}</p>
                {protocol.incomplete && (
                    <p>{t`Осіб без облікового запису, а також посади й групи, за які ще ніхто не діяв, додайте до маршруту самі.`}</p>
                )}
                <Link className={layout.link} to={`/documents/${protocol.contractId}`}>
                    {t`Відкрити договір`}
                </Link>
            </div>
        </Alert>
    );
}
