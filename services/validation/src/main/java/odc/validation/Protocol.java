package odc.validation;

/**
 * Protocol v1, the same names as {@code ODC.Platform/Infrastructure/Validation} holds on the cabinet's side: a change is
 * deployed on both sides together.
 */
final class Protocol {
    /** Validates a signed file. */
    static final String VALIDATIONS = "/v1/validations";

    /** Whether the service runs. */
    static final String LIVE = "/health/live";

    /** Whether it has trusted lists to validate with. */
    static final String READY = "/health/ready";

    /** How many bytes of the body are the signed file; the rest, if any, is the original it was signed apart from. */
    static final String SIGNED_LENGTH = "ODC-Signed-Length";

    /** Why there is no result. */
    static final String OUTCOME = "ODC-Outcome";

    /** The trace of the cabinet's request. */
    static final String TRACE = "ODC-Trace-Id";

    /** The request is not one of the protocol. */
    static final String INVALID_REQUEST = "invalid-request";

    /** Every place is taken. */
    static final String BUSY = "busy";

    /** There are no trusted lists, or they are older than allowed. */
    static final String LISTS_UNAVAILABLE = "lists-unavailable";

    /** DSS knows no signature in the file. */
    static final String NOT_SIGNED = "not-signed";

    /** The validation took longer than allowed. */
    static final String TOO_SLOW = "too-slow";

    /** DSS could not finish with the file. */
    static final String FAILED = "failed";

    private Protocol() {
    }
}
