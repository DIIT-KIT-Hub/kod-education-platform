import { useLingui } from "@lingui/react/macro";
import { Building2, FileKey2, FileSignature, Layers, Lock, Network, ShieldCheck, type LucideIcon } from "lucide-react";
import { Alert } from "@/shared/ui/Alert";
import { Icon } from "@/shared/ui/Icon";
import styles from "./SigningInfo.module.css";

/**
 * Props of {@link Tile}.
 */
interface TileProps {
    /** The icon in the badge. */
    readonly icon: LucideIcon;
    /** The heading. */
    readonly title: string;
    /** The text. */
    readonly children: string;
}

/**
 * A tile: an icon badge, a heading and a short text.
 * @param props The props.
 * @returns The tile.
 */
function Tile({ icon, title, children }: TileProps) {
    return (
        <li className={styles.tile}>
            <span className={styles.badge} aria-hidden="true">
                <Icon icon={icon} />
            </span>
            <h3 className={styles.tileTitle}>{title}</h3>
            <p className={styles.tileText}>{children}</p>
        </li>
    );
}

/**
 * What the signing tools support and how they keep the key safe: two rows of tiles under the tool.
 * @returns The sections.
 */
export function SigningInfo() {
    const { t } = useLingui();
    return (
        <div className={styles.info}>
            <section className={styles.section} aria-labelledby="signing-support">
                <h2 id="signing-support" className={styles.heading}>
                    {t`Що підтримується`}
                </h2>
                <ul className={styles.tiles}>
                    <Tile icon={FileKey2} title={t`Ключі`}>
                        {t`Файлові: Key-6.dat, *.pfx / *.p12, *.pk8, *.jks (ПриватБанк), *.zs2 — усіх кваліфікованих надавачів`}
                    </Tile>
                    <Tile icon={FileSignature} title={t`Формати`}>
                        {t`Як у Дії: XAdES, PAdES (PDF), CAdES, ASIC-E, ASIC-S; підпис окремо від даних або в одному файлі; алгоритм ДСТУ 4145 з ДСТУ 7564 або з ГОСТ 34.311`}
                    </Tile>
                    <Tile icon={Layers} title={t`Формати підпису`}>
                        {t`CAdES-X Long, CAdES-C, CAdES-T, CAdES-BES; для XAdES і PAdES — B-LTA, B-LT, B-T, B-B`}
                    </Tile>
                    <Tile icon={Building2} title={t`Надавачі`}>
                        {t`«Дія», ДПС, ПриватБанк, monobank, Вчасно, DepositSign та інші з переліку ЦЗО`}
                    </Tile>
                </ul>
            </section>
            <section className={styles.section} aria-labelledby="signing-security">
                <h2 id="signing-security" className={styles.heading}>
                    {t`Безпека`}
                </h2>
                <ul className={[styles.tiles, styles.security].join(" ")}>
                    <Tile icon={Lock} title={t`Ключ не покидає браузер`}>
                        {t`Ключ і пароль обробляються лише у Вашому браузері (Web Worker) і ніколи не надсилаються на сервер.`}
                    </Tile>
                    <Tile icon={ShieldCheck} title={t`Офіційна бібліотека`}>
                        {t`Використовується офіційна бібліотека ІІТ «Користувач ЦСК» (EUSignCP-JS).`}
                    </Tile>
                    <Tile icon={Network} title={t`Лише публічні запити`}>
                        {t`До серверів надавачів передаються лише публічні запити: перевірка статусу сертифіката та позначка часу.`}
                    </Tile>
                </ul>
            </section>
            <Alert tone="outline" title={t`Апаратні та хмарні ключі`}>
                {t`Поточна версія бібліотеки підтримує лише файлові ключі. Токени (Алмаз-1К, Кристал-1), хмарні ключі та «Дія.Підпис» потребують окремих компонентів надавачів — підключіть їх, коли вони знадобляться Вашій організації.`}
            </Alert>
        </div>
    );
}
