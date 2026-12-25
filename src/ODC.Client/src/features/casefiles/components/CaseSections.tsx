import { useLingui } from "@lingui/react/macro";
import { hasPermission, Permissions, useCurrentUser } from "@/shared/session/session";
import { Tab, Tabs } from "@/shared/ui/Tabs";

/**
 * Props of {@link CaseSections}.
 */
export interface CaseSectionsProps {
    /** The section on the screen. */
    readonly current: "nomenclature" | "expired" | "acts" | "long-term";
}

/**
 * The sections of the cases. A person who only reads documents has the nomenclature alone, so there is nothing to choose.
 * @param props The props.
 * @returns The tabs, or nothing.
 */
export function CaseSections({ current }: CaseSectionsProps) {
    const { t } = useLingui();
    const user = useCurrentUser();
    if (!hasPermission(user, Permissions.documentsCaseFiles) && !hasPermission(user, Permissions.documentsDestroy)) {
        return null;
    }

    return (
        <Tabs label={t`Розділи справ`}>
            {hasPermission(user, Permissions.documentsView) && (
                <>
                    <Tab to="/case-files" active={current === "nomenclature"}>
                        {t`Номенклатура`}
                    </Tab>
                    <Tab to="/case-files?view=expired" active={current === "expired"}>
                        {t`Строк зберігання минув`}
                    </Tab>
                </>
            )}
            <Tab to="/case-files/acts" active={current === "acts"}>
                {t`Акти про знищення`}
            </Tab>
            <Tab to="/case-files/long-term" active={current === "long-term"}>
                {t`Тривале зберігання`}
            </Tab>
        </Tabs>
    );
}
