import { useLingui } from "@lingui/react/macro";
import { useQuery } from "@tanstack/react-query";
import { BadgeCheck, Signature } from "lucide-react";
import { profileQuery } from "@/shared/session/profile";
import { SigningWizard } from "@/shared/signing/SigningWizard";
import { Card } from "@/shared/ui/Card";
import { PageHeader } from "@/shared/ui/PageHeader";
import { Tab, Tabs } from "@/shared/ui/Tabs";
import { SignedFiles } from "@/features/signing/components/SignedFiles";
import { SigningSecurity } from "@/features/signing/components/SigningSecurity";
import { SigningSupport } from "@/features/signing/components/SigningSupport";
import { VerifyPanel } from "@/features/signing/components/VerifyPanel";

/**
 * The tabs of the signing tools.
 * @param props The current tab.
 * @returns The tabs.
 */
function SigningTabs({ current }: { readonly current: "sign" | "verify" }) {
    const { t } = useLingui();
    return (
        <Tabs label={t`Інструменти підпису`}>
            <Tab to="/signing" active={current === "sign"} icon={Signature}>
                {t`Підписати`}
            </Tab>
            <Tab to="/signing/verify" active={current === "verify"} icon={BadgeCheck}>
                {t`Перевірити`}
            </Tab>
        </Tabs>
    );
}

/**
 * Signs any local files with a qualified electronic signature. The key never leaves the device; the files leave it only
 * when the person ticks «Зберегти копію в кабінеті», after the key was released (review R6-Q05). An account without a
 * taxpayer number is offered no copy and sees no list of kept files.
 * @returns The page.
 */
export function SignFilesPage() {
    const { t } = useLingui();
    // The kept copies need a taxpayer number: without one there is nothing to keep and nothing to list.
    const profile = useQuery(profileQuery);
    return (
        <>
            <PageHeader
                title={t`Підписання файлів`}
                subtitle={t`Підпишіть будь-який файл своїм електронним ключем. Підпис створюється у Вашому браузері — ключ нікуди не передається. Підписаний файл Ви завантажуєте на свій пристрій, а копію в кабінеті зберігаєте лише за бажанням.`}
            />
            <SigningTabs current="sign" />
            <Card>
                <SigningWizard target={{ kind: "files" }} active />
            </Card>
            {profile.data?.taxNumber && <SignedFiles />}
            <SigningSupport />
            <SigningSecurity />
        </>
    );
}

/**
 * Verifies a signed file.
 * @returns The page.
 */
export function VerifySignaturePage() {
    const { t } = useLingui();
    return (
        <>
            <PageHeader
                title={t`Перевірка підпису`}
                subtitle={t`Перевірте підписаний файл: хто підписав, ким виданий сертифікат, час підпису та цілісність даних.`}
            />
            <SigningTabs current="verify" />
            <Card>
                <VerifyPanel />
            </Card>
            <SigningSupport />
            <SigningSecurity />
        </>
    );
}
