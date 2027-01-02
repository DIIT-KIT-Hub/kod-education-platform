package odc.validation;

/** A file that gives no result; the reason is one of {@link Protocol}'s outcomes. */
final class Refusal extends Exception {
    private static final long serialVersionUID = 1L;

    /**
     * Creates the refusal.
     *
     * @param outcome the outcome
     */
    Refusal(final String outcome) {
        super(outcome);
    }

    /**
     * Creates the refusal because of a failure.
     *
     * @param outcome the outcome
     * @param cause   the failure
     */
    Refusal(final String outcome, final Throwable cause) {
        super(outcome, cause);
    }

    /**
     * The reason.
     *
     * @return one of {@link Protocol}'s outcomes
     */
    String outcome() {
        return getMessage();
    }
}
