import { useLingui } from "@lingui/react/macro";
import { useQueryClient } from "@tanstack/react-query";
import { LogOut } from "lucide-react";
import { useEffect, useEffectEvent, useState } from "react";
import { describeError } from "@/shared/api/problem";
import type { ExternalVisitDto } from "@/shared/api/schema";
import { SigningClient, type KeyOwner, type SignAlgorithm } from "@/shared/signing/client";
import { defaultAlgorithm } from "@/shared/signing/formats";
import { useKeyIdleLimit } from "@/shared/signing/keyIdle";
import { Button } from "@/shared/ui/Button";
import { StepProgress } from "@/shared/ui/StepProgress";
import { toast } from "@/shared/ui/Toast";
import { externalSigningApi, externalSources, readVisitAgain } from "@/features/external/api/externalSigningApi";
import { Presence } from "@/features/external/lib/presence";
import { endsVisit } from "@/features/external/lib/visit";
import { EuropeanIdentification } from "./EuropeanIdentification";
import { Identification } from "./Identification";
import { InvitedDocument } from "./InvitedDocument";

/**
 * How a visit ended.
 */
export type VisitEnd = "refused" | "closed" | "left";

/**
 * Props of {@link Visit}.
 */
export interface VisitProps {
    /** The visit under way. */
    readonly visit: ExternalVisitDto;
    /** Called when it is over. */
    readonly onEnd: (end: VisitEnd) => void;
}

/**
 * A visit from the proof of who the person is to the signature. One worker serves both, so the key is read once; it is let
 * go when the page is left or hidden, when nobody uses it, and before the signature is sent.
 * @param props The props.
 * @returns The steps.
 */
export function Visit({ visit, onEnd }: VisitProps) {
    const { t } = useLingui();
    const queryClient = useQueryClient();
    const [client] = useState(() => new SigningClient(externalSources));
    const [owner, setOwner] = useState<KeyOwner | null>(null);
    const [algorithm, setAlgorithm] = useState<SignAlgorithm>(defaultAlgorithm);
    const [presence] = useState(() => new Presence());
    const [leaving, setLeaving] = useState(false);
    // Whether the key is at work: the statement or the document is being signed and sent.
    const [busy, setBusy] = useState(false);

    const hide = useEffectEvent(() => {
        presence.leave();
        client.resetKey().catch(() => undefined);
        setOwner(null);
    });

    useKeyIdleLimit(owner !== null && !busy, () => {
        client.resetKey().catch(() => undefined);
        setOwner(null);
    });

    useEffect(() => {
        window.addEventListener("pagehide", hide);
        return () => window.removeEventListener("pagehide", hide);
    }, []);

    // Leaving the page wipes the key the worker held.
    useEffect(
        () => () => {
            presence.leave();
            client.dispose();
        },
        [client, presence],
    );

    /**
     * Ends the visit in this browser at the person's wish. One that could not be ended still stands, so the page says so
     * and stays: the next person at this computer would find it open.
     */
    async function leave(): Promise<void> {
        setLeaving(true);
        try {
            await externalSigningApi.leave();
        } catch (failure) {
            if (!endsVisit(failure)) {
                toast(describeError(failure, t`Не вдалося завершити роботу із запрошенням. Спробуйте ще раз.`), { tone: "error" });
                setLeaving(false);
                return;
            }
        }

        onEnd("left");
    }

    const step = {
        client,
        owner,
        onOwner: setOwner,
        algorithm,
        onAlgorithm: setAlgorithm,
        onClosed: () => onEnd("closed"),
        presence,
        busy,
        onBusyChange: setBusy,
    };
    const proven = visit.stage === "Document";
    return (
        <>
            <StepProgress
                label={t`Кроки підписання`}
                steps={[t`Код із листа`, t`Підтвердження особи`, t`Документ і підпис`]}
                current={proven ? 2 : 1}
            />
            {proven ? (
                <InvitedDocument {...step} onRefused={() => onEnd("refused")} />
            ) : visit.european ? (
                <EuropeanIdentification
                    organization={visit.organization}
                    onProven={() => readVisitAgain(queryClient)}
                    onClosed={step.onClosed}
                />
            ) : (
                <Identification {...step} visit={visit} onProven={() => readVisitAgain(queryClient)} />
            )}
            <div>
                <Button variant="ghost" icon={LogOut} busy={leaving} onClick={() => void leave()}>
                    {t`Завершити роботу із запрошенням`}
                </Button>
            </div>
        </>
    );
}
