import { useLingui } from "@lingui/react/macro";
import { ArrowDown, ArrowUp, Trash2 } from "lucide-react";
import { Button } from "@/shared/ui/Button";

/**
 * Props of {@link AnnexButtons}.
 */
export interface AnnexButtonsProps {
    /** The title of the annex, which the names of the buttons end with. */
    readonly title: string;
    /** Its place, from 0. */
    readonly index: number;
    /** How many annexes there are. */
    readonly count: number;
    /** Whether it stays with the document: it came with an incoming one a journal holds. */
    readonly fixed?: boolean;
    /** Whether nothing may be pressed now. */
    readonly disabled: boolean;
    /** Moves the annex one place up (-1) or down (1). */
    readonly onMove: (by: -1 | 1) => void;
    /** Takes the annex off. */
    readonly onRemove: () => void;
}

/**
 * The buttons that move an annex among the others and take it off.
 * @param props The props.
 * @returns The buttons.
 */
export function AnnexButtons({ title, index, count, fixed = false, disabled, onMove, onRemove }: AnnexButtonsProps) {
    const { t } = useLingui();
    return (
        <>
            <Button variant="ghost" iconOnly icon={ArrowUp} disabled={disabled || index === 0} onClick={() => onMove(-1)}>
                {t`Перемістити вище: ${title}`}
            </Button>
            <Button variant="ghost" iconOnly icon={ArrowDown} disabled={disabled || index === count - 1} onClick={() => onMove(1)}>
                {t`Перемістити нижче: ${title}`}
            </Button>
            {!fixed && (
                <Button variant="ghost" iconOnly icon={Trash2} disabled={disabled} onClick={onRemove}>
                    {t`Прибрати додаток: ${title}`}
                </Button>
            )}
        </>
    );
}
