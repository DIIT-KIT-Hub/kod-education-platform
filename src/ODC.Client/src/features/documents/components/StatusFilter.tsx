import { useLingui } from "@lingui/react/macro";
import { documentStatusNames } from "@/shared/i18n/display";
import { Select, type SelectProps } from "@/shared/ui/Select";
import { registerStatuses } from "@/features/documents/lib/registerFilters";

/**
 * The filter of the register by the state of a document: as wide as its choice in the row (`fit`), as wide as its field in the panel.
 * @param props The props of the select but its options.
 * @returns The select.
 */
export function StatusFilter(props: Omit<SelectProps, "options">) {
    const { t } = useLingui();
    return (
        <Select
            {...props}
            options={[
                { value: "", label: t`Усі статуси` },
                ...registerStatuses.map((status) => ({ value: status, label: t(documentStatusNames[status]) })),
            ]}
        />
    );
}
