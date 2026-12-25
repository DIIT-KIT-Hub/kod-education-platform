import { useLingui } from "@lingui/react/macro";
import type { ProvisionedByDto } from "@/shared/api/schema";
import { formatDateTime } from "@/shared/i18n/format";

/**
 * Props of {@link ProvisionedBy}.
 */
export interface ProvisionedByProps {
    /** The provisioning connection that created the account. */
    readonly source: ProvisionedByDto;
}

/**
 * Names the connection of the organization's system that created an account, and whether it still keeps it.
 * @param props The props.
 * @returns The name.
 */
export function ProvisionedBy({ source }: ProvisionedByProps) {
    const { t } = useLingui();
    const connection = source.connectionName;
    return <span title={formatDateTime(source.createdAt)}>{source.isKept ? connection : t`${connection} (більше не керує цим записом)`}</span>;
}
