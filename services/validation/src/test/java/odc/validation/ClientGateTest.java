package odc.validation;

import static org.junit.jupiter.api.Assertions.assertEquals;
import static org.junit.jupiter.api.Assertions.assertNull;

import java.time.Instant;
import java.time.temporal.ChronoUnit;
import java.util.Date;
import java.util.Set;
import org.bouncycastle.asn1.x509.KeyPurposeId;
import org.junit.jupiter.api.BeforeAll;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.ValueSource;

/** Who is let in: the rules of {@code ClientGate} of the services in .NET. */
class ClientGateTest {
    private static TestCertificates.Issued authority;
    private static ClientGate gate;

    @BeforeAll
    static void prepare() throws Exception {
        authority = TestCertificates.authority("Stack");
        gate = new ClientGate(authority.certificate(), Set.of("odc-web"));
    }

    @Test
    void admitsAnAllowedClient() throws Exception {
        assertEquals("odc-web", gate.admit(TestCertificates.client(authority, "CN=odc-web").certificate(), new Date()));
    }

    @ParameterizedTest
    @ValueSource(strings = {"CN=odc-worker", "CN=ODC-WEB", "CN=odc-web,CN=odc-web", "CN=odc-worker,CN=odc-web", "O=odc-web", "CN=odc-web+OU=x"})
    void refusesAnyOtherName(final String subject) throws Exception {
        assertNull(gate.admit(TestCertificates.client(authority, subject).certificate(), new Date()));
    }

    @Test
    void refusesNobody() {
        assertNull(gate.admit(null, new Date()));
    }

    @Test
    void refusesACertificateOfAnotherAuthorityOfTheSameName() throws Exception {
        final TestCertificates.Issued other = TestCertificates.authority("Stack");
        assertNull(gate.admit(TestCertificates.client(other, "CN=odc-web").certificate(), new Date()));
    }

    @Test
    void refusesACertificateIssuedForServers() throws Exception {
        final TestCertificates.Issued issued = TestCertificates.issue(
                authority, "CN=odc-web", KeyPurposeId.id_kp_serverAuth, false, Instant.now().plus(1, ChronoUnit.DAYS));
        assertNull(gate.admit(issued.certificate(), new Date()));
    }

    @Test
    void refusesAnAuthority() throws Exception {
        final TestCertificates.Issued issued = TestCertificates.issue(
                authority, "CN=odc-web", KeyPurposeId.id_kp_clientAuth, true, Instant.now().plus(1, ChronoUnit.DAYS));
        assertNull(gate.admit(issued.certificate(), new Date()));
    }

    @Test
    void refusesACertificateThatEnded() throws Exception {
        final TestCertificates.Issued issued = TestCertificates.issue(
                authority, "CN=odc-web", KeyPurposeId.id_kp_clientAuth, false, Instant.now().minus(1, ChronoUnit.DAYS));
        assertNull(gate.admit(issued.certificate(), new Date()));
    }
}
