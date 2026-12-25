import { useLingui } from "@lingui/react/macro";
import type { ContractDisagreementState } from "@/shared/api/schema";
import { disagreementStateNames, disagreementStates } from "@/shared/contracts/disagreements";
import { Field } from "@/shared/ui/Field";
import { Select } from "@/shared/ui/Select";

/**
 * Props of {@link DisagreementFilter}.
 */
export interface DisagreementFilterProps {
    /** The state the register is narrowed to. */
    readonly value: ContractDisagreementState | undefined;
    /** Called with the state as a parameter of the view; an empty text takes the filter off. */
    readonly onChoose: (value: string) => void;
}

/**
 * Narrows the register by the disagreements of the parties.
 * @param props The props.
 * @returns The field.
 */
export function DisagreementFilter({ value, onChoose }: DisagreementFilterProps) {
    const { t } = useLingui();
    return (
        <Field label={t`Розбіжності`}>
            {(ids) => (
                <Select
                    {...ids}
                    value={value ?? ""}
                    onChange={onChoose}
                    options={[
                        { value: "", label: t`Усі договори` },
                        ...disagreementStates.map((state) => ({ value: state, label: t(disagreementStateNames[state]) })),
                    ]}
                />
            )}
        </Field>
    );
}
