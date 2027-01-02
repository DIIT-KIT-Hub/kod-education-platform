package odc.validation;

/** Validates one signed file ({@link DocumentValidation}; the tests put a function in its place). */
@FunctionalInterface
interface FileValidation {
    /**
     * Validates a file.
     *
     * @param signed   the signed file
     * @param original the document it was signed apart from, or {@code null}
     * @return what was concluded
     * @throws Refusal when there is no result
     */
    ValidationResult validate(byte[] signed, byte[] original) throws Refusal;
}
