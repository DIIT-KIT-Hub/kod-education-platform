import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { FolderArchive } from "lucide-react";
import { useState } from "react";
import type { CaseFileListItemDto } from "@/shared/api/schema";
import { formatDay } from "@/shared/i18n/format";
import layout from "@/shared/styles/layout.module.css";
import { Checkbox } from "@/shared/ui/Checkbox";
import { EmptyState } from "@/shared/ui/EmptyState";
import { Pager } from "@/shared/ui/Pager";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { caseFilesQuery } from "@/features/casefiles/api/caseFilesApi";
import { canBeDestroyed, maxCasesOfAct } from "@/features/casefiles/lib/caseFiles";

/** How many cases a page of the choice shows. */
const pageSize = 20;

/**
 * Props of {@link CaseChoice}.
 */
export interface CaseChoiceProps {
    /** The chosen cases. */
    readonly chosen: readonly CaseFileListItemDto[];
    /** Called with the chosen cases after a change. */
    readonly onChange: (chosen: readonly CaseFileListItemDto[]) => void;
}

/**
 * Chooses the cases of an act among the closed ones whose retention period is over. A case under a hold is shown but cannot be
 * chosen.
 * @param props The props.
 * @returns The list of check boxes.
 */
export function CaseChoice({ chosen, onChange }: CaseChoiceProps) {
    const { t } = useLingui();
    const [page, setPage] = useState(1);
    const result = useQuery(caseFilesQuery({ expired: true, kept: true, page, pageSize }));
    const most = maxCasesOfAct;
    if (result.isPending) {
        return <SkeletonList rows={4} />;
    }

    if (!result.data) {
        return null;
    }

    if (result.data.totalCount === 0) {
        return (
            <EmptyState
                icon={FolderArchive}
                title={t`Немає справ, строк зберігання яких минув`}
                text={t`Тут з'являться закриті справи, строк зберігання яких минув і які ще не внесено до акта.`}
            />
        );
    }

    /**
     * What stands under the title of a case.
     * @param item The case.
     * @returns The words.
     */
    function hintOf(item: CaseFileListItemDto): string {
        const { index, year, unitName } = item;
        const until = formatDay(item.retainUntil);
        return item.isHeld
            ? t`${index} (${year}), ${unitName}. Знищення заборонено, тому внести справу до акта не можна.`
            : t`${index} (${year}), ${unitName}. Зберігали до ${until}.`;
    }

    return (
        <div className={layout.stack}>
            <div className={layout.stackSm} role="group" aria-label={t`Справи, строк зберігання яких минув`}>
                {result.data.items.map((item) => {
                    const checked = chosen.some((other) => other.id === item.id);
                    return (
                        <Checkbox
                            key={item.id}
                            checked={checked}
                            disabled={!checked && (!canBeDestroyed(item) || chosen.length >= most)}
                            hint={hintOf(item)}
                            onChange={(event) =>
                                onChange(event.currentTarget.checked ? [...chosen, item] : chosen.filter((other) => other.id !== item.id))
                            }
                        >
                            {item.title}
                        </Checkbox>
                    );
                })}
            </div>
            <Pager page={page} pageSize={pageSize} totalCount={result.data.totalCount} onPage={setPage} />
            {chosen.length >= most && <p className={layout.muted}>{t`До одного акта можна внести не більше ${most} справ.`}</p>}
        </div>
    );
}
