import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { Network, Plus, SearchX, Settings } from "lucide-react";
import { useViewParams } from "@/shared/lib/viewParams";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { ButtonLink } from "@/shared/ui/Button";
import { Card } from "@/shared/ui/Card";
import { EmptyState } from "@/shared/ui/EmptyState";
import { FilterBar } from "@/shared/ui/FilterBar";
import { PageHeader } from "@/shared/ui/PageHeader";
import { ResetFilters } from "@/shared/ui/ResetFilters";
import { SearchInput } from "@/shared/ui/SearchInput";
import { SkeletonList } from "@/shared/ui/Skeleton";
import { unitTreeQuery } from "@/features/structure/api/structureApi";
import { filterTree, UnitTree } from "@/features/structure/components/UnitTree";

/**
 * The organizational tree: every organization with its units, filtered by name or code.
 * @returns The page.
 */
export function StructurePage() {
    const { t } = useLingui();
    const user = useCurrentUser();
    const [params, setParams] = useViewParams();
    const search = params.get("search") ?? "";
    const tree = useQuery(unitTreeQuery);
    const canManage = hasPermission(user, Permissions.structureManage);
    const canCreateOrganization = canManage && hasPermission(user, Permissions.administrationAll);
    const text = search.trim().toLocaleLowerCase();
    const nodes = tree.data ? filterTree(tree.data, text) : [];

    /**
     * Narrows the tree.
     * @param value The text; an empty one shows the whole tree.
     */
    function find(value: string): void {
        const next = new URLSearchParams(params);
        if (value) {
            next.set("search", value);
        } else {
            next.delete("search");
        }

        setParams(next, { replace: true });
    }

    return (
        <>
            <PageHeader
                title={t`Структура`}
                subtitle={t`Підрозділи організації та їхні працівники.`}
                actions={
                    canManage && (
                        <>
                            <ButtonLink to="/admin/units" variant="secondary" icon={Settings}>
                                {t`Керувати структурою`}
                            </ButtonLink>
                            {canCreateOrganization && (
                                <ButtonLink to="/admin/units/new?top=true" icon={Plus}>
                                    {t`Нова організація`}
                                </ButtonLink>
                            )}
                        </>
                    )
                }
            />

            {tree.data && tree.data.length > 0 && (
                <FilterBar search={<SearchInput compact value={search} placeholder={t`Назва, абревіатура, код`} onSearch={find} />} />
            )}

            {tree.isPending && <SkeletonList rows={10} media="icon" lines={1} nested framed />}
            {tree.data && (
                <Card>
                    {tree.data.length === 0 ? (
                        <EmptyState icon={Network} title={t`Структуру ще не заповнено`} />
                    ) : nodes.length === 0 ? (
                        <EmptyState icon={SearchX} title={t`Підрозділів не знайдено`} text={t`Спробуйте іншу назву або код.`}>
                            <ResetFilters onReset={() => find("")} />
                        </EmptyState>
                    ) : (
                        // A new search opens the branches that lead to the results again.
                        <UnitTree key={text} nodes={nodes} expanded={text.length > 0} />
                    )}
                </Card>
            )}
        </>
    );
}
