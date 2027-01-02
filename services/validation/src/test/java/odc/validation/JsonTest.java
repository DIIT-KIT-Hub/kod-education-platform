package odc.validation;

import static org.junit.jupiter.api.Assertions.assertEquals;
import static org.junit.jupiter.api.Assertions.assertTrue;

import java.nio.charset.StandardCharsets;
import java.time.Instant;
import java.util.List;
import org.junit.jupiter.api.Test;

/** The shape of the answer, which {@code EuropeanValidatorTests} of the cabinet reads in the same form. */
class JsonTest {
    private static final Instant AT = Instant.parse("2027-01-02T03:04:05Z");

    @Test
    void writesAnAnswer() {
        final SignatureFinding whole = new SignatureFinding(
                "ab", "ef", "TOTAL_PASSED", null, "QESig", "CN=Олена \"О\"", "CN=Authority", "12", AT, SignatureFinding.TimeSource.TIME_STAMP,
                "PAdES-BASELINE-LT", List.of(new TimestampFinding("01", "PASSED", "QTSA", AT), new TimestampFinding(null, "INDETERMINATE", null, null)));
        final SignatureFinding bare = new SignatureFinding(
                "cd", null, "INDETERMINATE", "NO_SIGNING_CERTIFICATE_FOUND", null, null, null, null, null, SignatureFinding.TimeSource.NONE, null, List.of());
        final ValidationResult result = new ValidationResult(
                List.of(whole, bare), AT, "<x/>".getBytes(StandardCharsets.UTF_8), "%PDF".getBytes(StandardCharsets.UTF_8));

        assertEquals(
                "{\"signatures\":[{\"signatureSha256\":\"ab\",\"certificateSha256\":\"ef\",\"indication\":\"TOTAL_PASSED\",\"qualification\":\"QESig\","
                        + "\"signer\":\"CN=Олена \\\"О\\\"\",\"issuer\":\"CN=Authority\",\"serialNumber\":\"12\","
                        + "\"signingTime\":\"2027-01-02T03:04:05Z\",\"timeSource\":\"TimeStamp\",\"level\":\"PAdES-BASELINE-LT\","
                        + "\"timestamps\":[{\"certificateSha256\":\"01\",\"indication\":\"PASSED\",\"qualification\":\"QTSA\","
                        + "\"time\":\"2027-01-02T03:04:05Z\"},{\"indication\":\"INDETERMINATE\"}]},"
                        + "{\"signatureSha256\":\"cd\",\"indication\":\"INDETERMINATE\",\"subIndication\":\"NO_SIGNING_CERTIFICATE_FOUND\","
                        + "\"timeSource\":\"None\",\"timestamps\":[]}],\"listsAt\":\"2027-01-02T03:04:05Z\",\"etsiReport\":\"PHgvPg==\",\"pdfReport\":\"JVBERg==\"}",
                Json.write(result.toJson()));
    }

    @Test
    void keepsATextOnOneLine() {
        assertEquals("\"a\\u000ab\\u2028c\\u0000\\\\\"", Json.write("a\nb\u2028c\0\\"));
        assertTrue(Json.write("\ud800").contains("\\ufffd"));
    }
}
