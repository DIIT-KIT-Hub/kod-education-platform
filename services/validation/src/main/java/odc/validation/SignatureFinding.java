package odc.validation;

import java.time.Instant;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * What DSS concluded about one signature, in its own words.
 *
 * @param signatureSha256 the SHA-256 of the signature's value, by which the cabinet knows which signature this is
 * @param certificateSha256 the SHA-256 of the signer's certificate as DSS took it, or {@code null} when none was found:
 *                        the cabinet compares it with the certificate it read from the signature itself
 * @param indication      the main indication of ETSI EN 319 102-1 (TOTAL_PASSED, TOTAL_FAILED, INDETERMINATE)
 * @param subIndication   the sub-indication, or {@code null}
 * @param qualification   what DSS calls the qualification (QESig, AdESig-QC, N/A …), or {@code null}
 * @param signer          the subject of the signer's certificate, or {@code null} when none was found
 * @param issuer          its issuer, or {@code null}
 * @param serialNumber    its serial number in decimal digits, or {@code null}
 * @param signingTime     the signing time DSS reports, or {@code null}
 * @param timeSource      where that time is from
 * @param level           the format with the level (PAdES-BASELINE-LT), or {@code null}
 * @param timestamps      what DSS concluded about every time-stamp that belongs to the signature
 */
record SignatureFinding(
        String signatureSha256,
        String certificateSha256,
        String indication,
        String subIndication,
        String qualification,
        String signer,
        String issuer,
        String serialNumber,
        Instant signingTime,
        TimeSource timeSource,
        String level,
        List<TimestampFinding> timestamps) {
    /** Where a signing time is from. */
    enum TimeSource {
        /** A time-stamp DSS took for a proof of existence. */
        TIME_STAMP("TimeStamp"),

        /** The time the signer's computer wrote. */
        CLAIMED("Claimed"),

        /** The signature holds no time. */
        NONE("None");

        private final String name;

        TimeSource(final String name) {
            this.name = name;
        }
    }

    /**
     * The finding as the protocol writes it.
     *
     * @return the names and values, without those that are missing
     */
    Map<String, Object> toJson() {
        final Map<String, Object> json = new LinkedHashMap<>();
        json.put("signatureSha256", signatureSha256);
        put(json, "certificateSha256", certificateSha256);
        json.put("indication", indication);
        put(json, "subIndication", subIndication);
        put(json, "qualification", qualification);
        put(json, "signer", signer);
        put(json, "issuer", issuer);
        put(json, "serialNumber", serialNumber);
        put(json, "signingTime", signingTime);
        json.put("timeSource", timeSource.name);
        put(json, "level", level);
        json.put("timestamps", timestamps.stream().map(TimestampFinding::toJson).toList());
        return json;
    }

    static void put(final Map<String, Object> json, final String name, final Object value) {
        if (value != null) {
            json.put(name, value);
        }
    }
}
