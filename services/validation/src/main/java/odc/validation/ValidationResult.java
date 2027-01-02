package odc.validation;

import java.time.Instant;
import java.util.Base64;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * What the service answers about a file.
 *
 * @param signatures the signatures DSS found
 * @param listsAt    when the trusted lists used were last fetched
 * @param etsiReport the validation report of ETSI TS 119 102-2 (XML)
 * @param pdfReport  the simple report as a PDF
 */
record ValidationResult(List<SignatureFinding> signatures, Instant listsAt, byte[] etsiReport, byte[] pdfReport) {
    /**
     * The answer as the protocol writes it.
     *
     * @return the names and values
     */
    Map<String, Object> toJson() {
        final Map<String, Object> json = new LinkedHashMap<>();
        json.put("signatures", signatures.stream().map(SignatureFinding::toJson).toList());
        json.put("listsAt", listsAt);
        json.put("etsiReport", Base64.getEncoder().encodeToString(etsiReport));
        json.put("pdfReport", Base64.getEncoder().encodeToString(pdfReport));
        return json;
    }
}
