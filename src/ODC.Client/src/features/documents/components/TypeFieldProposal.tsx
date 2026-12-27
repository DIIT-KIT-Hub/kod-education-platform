import type { DocumentFieldDefinitionDto } from "@/shared/api/schema";
import type { CaptureReading } from "@/features/documents/hooks/useCapture";
import { ownFieldText } from "@/features/documents/lib/capture";
import { valueOf, type FieldValues } from "@/features/documents/lib/documentFields";
import { CaptureProposal } from "./CaptureProposal";

/**
 * Props of {@link TypeFieldProposal}.
 */
export interface TypeFieldProposalProps {
    /** What was read from the file. */
    readonly reading: CaptureReading;
    /** The own field of the type. */
    readonly field: DocumentFieldDefinitionDto;
    /** The values of the form. */
    readonly values: FieldValues;
    /** Called with the values once the person took the proposal. */
    readonly onChange: (values: FieldValues) => void;
}

/**
 * What the file says about an own field of the type: only one whose meaning the administrator named is looked for.
 * @param props The props.
 * @returns The proposal, or nothing.
 */
export function TypeFieldProposal({ reading, field, values, onChange }: TypeFieldProposalProps) {
    if (!field.meaning) {
        return null;
    }

    return (
        <CaptureProposal
            reading={reading}
            slot={`field ${field.key}`}
            field={field.meaning}
            label={field.label}
            current={valueOf(field, values)}
            textOf={(value) => ownFieldText(field, value)}
            onTake={(text) => onChange({ ...values, [field.key]: text })}
        />
    );
}
