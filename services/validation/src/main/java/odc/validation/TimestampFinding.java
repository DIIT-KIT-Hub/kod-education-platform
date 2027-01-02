package odc.validation;

import java.time.Instant;
import java.util.LinkedHashMap;
import java.util.Map;

/**
 * What DSS concluded about one time-stamp of a signature, in its own words.
 *
 * @param certificateSha256 the SHA-256 of the certificate of the service that made it, or {@code null} when none was found
 * @param indication        the indication of the time-stamp (PASSED, FAILED, INDETERMINATE)
 * @param qualification     what DSS calls its qualification (QTSA, TSA, N/A), or {@code null}
 * @param time              the time it states, or {@code null}
 */
record TimestampFinding(String certificateSha256, String indication, String qualification, Instant time) {
    /**
     * The finding as the protocol writes it.
     *
     * @return the names and values, without those that are missing
     */
    Map<String, Object> toJson() {
        final Map<String, Object> json = new LinkedHashMap<>();
        SignatureFinding.put(json, "certificateSha256", certificateSha256);
        json.put("indication", indication);
        SignatureFinding.put(json, "qualification", qualification);
        SignatureFinding.put(json, "time", time);
        return json;
    }
}
