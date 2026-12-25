import { useLingui } from "@lingui/react/macro";
import { UserX } from "lucide-react";
import type { DocumentStageDto, StageAddresseeDto } from "@/shared/api/schema";
import { participantRoleNames } from "@/shared/i18n/display";
import { insideQuotes } from "@/shared/lib/quotes";
import layout from "@/shared/styles/layout.module.css";
import { Alert } from "@/shared/ui/Alert";
import { isAddressee } from "@/features/documents/lib/addressees";
import { AddresseeMark } from "./AddresseeMark";
import styles from "./StageAddressees.module.css";

/**
 * The positions and groups a stage is addressed to: anybody of one of them acts for all of it.
 * @param props The stage.
 * @returns The list, or nothing for a stage of people alone.
 */
export function StageAddressees({ stage }: { readonly stage: DocumentStageDto }) {
    return (
        stage.addressees.length > 0 && (
            <ul className={styles.addressees}>
                {stage.addressees.map((addressee) => (
                    <Addressee key={addressee.id} addressee={addressee} />
                ))}
            </ul>
        )
    );
}

/**
 * A position or a group of a stage, with a warning while nobody stands behind it.
 * @param props The position or the group.
 * @returns The row.
 */
function Addressee({ addressee }: { readonly addressee: StageAddresseeDto }) {
    const { t } = useLingui();
    const { kind } = addressee;
    const name = insideQuotes(addressee.name);
    return (
        <li className={layout.stackSm}>
            <span className={styles.addressee}>
                {isAddressee(kind) && <AddresseeMark kind={kind} />}
                <span className={styles.text}>
                    <span className={layout.strong}>{kind === "Group" ? t`Група «${name}»: будь-хто` : t`Посада «${name}»: будь-хто`}</span>
                    <span className={layout.muted}>{t(participantRoleNames[addressee.role])}</span>
                </span>
            </span>
            {addressee.isUnfilled && (
                <Alert tone="outline" icon={UserX}>
                    {kind === "Group"
                        ? t`У групі нікому виконати цей крок. Етап чекатиме, доки до неї додадуть людей.`
                        : t`Посаду зараз ніхто не обіймає. Етап чекатиме, доки на неї когось призначать.`}
                </Alert>
            )}
        </li>
    );
}
