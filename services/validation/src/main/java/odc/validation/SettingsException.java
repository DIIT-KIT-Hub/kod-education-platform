package odc.validation;

/** A setting the service does not start with. The message is for the operator and repeats no content of a file. */
public final class SettingsException extends Exception {
    private static final long serialVersionUID = 1L;

    /**
     * Creates the refusal.
     *
     * @param message which setting, and what is wrong with it
     */
    public SettingsException(final String message) {
        super(message);
    }
}
