import { useEffect, useRef, useState } from "react";

/**
 * What {@link useRefusedCode} needs of a form with one code field.
 */
export interface CodeForm {
    /** Empties the form (`reset` of react-hook-form). */
    readonly reset: (values: { code: string }) => void;
    /** Moves the focus to the field (`setFocus` of react-hook-form). */
    readonly setFocus: (name: "code") => void;
    /** Whether a code is being checked: the field is disabled meanwhile and cannot take the focus. */
    readonly checking: boolean;
}

/**
 * Gets a code field ready for another code after a refused one: empties it and, once it can be typed into again, gives
 * it back the focus it lost while it was disabled. Nothing is sent: a refused code is never checked again on its own.
 * @param form The form.
 * @returns Called when a code was refused.
 */
export function useRefusedCode({ reset, setFocus, checking }: CodeForm): () => void {
    const [refusals, setRefusals] = useState(0);
    const answered = useRef(0);

    // Once per refusal: a right code that follows must not take the focus back from the next step.
    useEffect(() => {
        if (refusals > answered.current && !checking) {
            answered.current = refusals;
            setFocus("code");
        }
    }, [refusals, checking, setFocus]);

    return () => {
        reset({ code: "" });
        setRefusals((count) => count + 1);
    };
}
