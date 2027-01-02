package odc.validation;

import static org.junit.jupiter.api.Assertions.assertEquals;
import static org.junit.jupiter.api.Assertions.assertThrows;

import java.io.IOException;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.nio.file.Path;
import java.security.KeyStore;
import java.security.cert.Certificate;
import java.time.Duration;
import java.util.Set;
import javax.net.ssl.KeyManagerFactory;
import javax.net.ssl.SSLContext;
import javax.net.ssl.TrustManagerFactory;
import org.junit.jupiter.api.AfterEach;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.io.TempDir;

/** The real server on a free port, without lists and without the network: who is heard and which requests are refused. */
class ValidationServerTest {
    /** The largest body of the test's server: above what the server of the JDK reads by itself for a request it closes. */
    private static final int LIMIT = 4 * 1024 * 1024;

    @TempDir
    private Path folder;

    private TestCertificates.Issued authority;
    private ValidationServer server;

    @BeforeEach
    void start() throws Exception {
        authority = TestCertificates.authority("Stack");
        authority.write(folder.resolve("ca.crt"), folder.resolve("ca.key"));
        TestCertificates.server(authority).write(folder.resolve("tls.crt"), folder.resolve("tls.key"));
        final Settings settings = new Settings(
                0,
                folder.resolve("tls.crt"),
                folder.resolve("tls.key"),
                folder.resolve("ca.crt"),
                Set.of("odc-web"),
                folder.resolve("lists"),
                null,
                Duration.ofHours(6),
                Duration.ofHours(72),
                1,
                Duration.ofSeconds(5),
                LIMIT,
                folder);

        // Never started, so there are no lists: what comes after them is not reached here.
        server = new ValidationServer(settings, new TrustedLists(settings), (signed, original) -> {
            throw new Refusal(Protocol.NOT_SIGNED);
        });
        server.start();
    }

    @AfterEach
    void stop() {
        server.stop();
    }

    @Test
    void livesForAnAllowedClient() throws Exception {
        assertEquals(200, send("CN=odc-web", request(Protocol.LIVE).GET()).statusCode());
    }

    @Test
    void isNotReadyWithoutLists() throws Exception {
        final HttpResponse<String> answer = send("CN=odc-web", request(Protocol.READY).GET());
        assertEquals(503, answer.statusCode());
        assertEquals(Protocol.LISTS_UNAVAILABLE, answer.headers().firstValue(Protocol.OUTCOME).orElseThrow());
    }

    @Test
    void turnsAwayAClientThatIsNotNamed() throws Exception {
        assertEquals(403, send("CN=odc-worker", request(Protocol.LIVE).GET()).statusCode());
    }

    @Test
    void breaksTheHandshakeWithoutACertificate() {
        assertThrows(IOException.class, () -> client(null).send(request(Protocol.LIVE).GET().build(), HttpResponse.BodyHandlers.ofString()));
    }

    @Test
    void refusesAWrongAddressAndMethod() throws Exception {
        assertEquals(404, send("CN=odc-web", request("/v1/other").GET()).statusCode());
        assertEquals(405, send("CN=odc-web", request(Protocol.VALIDATIONS).GET()).statusCode());
    }

    @Test
    void refusesABodyThatIsTooLong() throws Exception {
        assertEquals(413, send("CN=odc-web", file(new byte[LIMIT + 1], Integer.toString(LIMIT + 1))).statusCode());
    }

    @Test
    void refusesALengthThatDoesNotFit() throws Exception {
        assertEquals(400, send("CN=odc-web", file(new byte[10], "11")).statusCode());
        assertEquals(400, send("CN=odc-web", file(new byte[10], "0")).statusCode());
        assertEquals(400, send("CN=odc-web", file(new byte[10], "ten")).statusCode());
    }

    @Test
    void validatesNothingWithoutLists() throws Exception {
        assertEquals(503, send("CN=odc-web", file(new byte[10], "10")).statusCode());
    }

    @Test
    void answersAClientThatStillSendsALargeFile() throws Exception {
        // The refusal is decided by the headers alone; the client must get it though megabytes of the body are still on their way.
        for (int i = 0; i < 4; i++) {
            final HttpResponse<String> answer = send("CN=odc-web", file(new byte[LIMIT], Integer.toString(LIMIT)));
            assertEquals(503, answer.statusCode());
            assertEquals(Protocol.LISTS_UNAVAILABLE, answer.headers().firstValue(Protocol.OUTCOME).orElseThrow());
        }

        assertEquals(400, send("CN=odc-web", file(new byte[LIMIT], Integer.toString(LIMIT + 1))).statusCode());
    }

    private HttpRequest.Builder request(final String path) {
        return HttpRequest.newBuilder(URI.create("https://localhost:" + server.port() + path)).version(HttpClient.Version.HTTP_1_1);
    }

    private HttpRequest.Builder file(final byte[] body, final String signedLength) {
        return request(Protocol.VALIDATIONS)
                .header(Protocol.SIGNED_LENGTH, signedLength)
                .POST(HttpRequest.BodyPublishers.ofByteArray(body));
    }

    private HttpResponse<String> send(final String subject, final HttpRequest.Builder request) throws Exception {
        return client(subject).send(request.build(), HttpResponse.BodyHandlers.ofString());
    }

    private HttpClient client(final String subject) throws Exception {
        final KeyStore trusted = KeyStore.getInstance("PKCS12");
        trusted.load(null, null);
        trusted.setCertificateEntry("authority", authority.certificate());
        final TrustManagerFactory trust = TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm());
        trust.init(trusted);

        final KeyStore own = KeyStore.getInstance("PKCS12");
        own.load(null, null);
        if (subject != null) {
            final TestCertificates.Issued issued = TestCertificates.client(authority, subject);
            own.setKeyEntry("client", issued.key(), new char[0], new Certificate[] {issued.certificate()});
        }

        final KeyManagerFactory keys = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm());
        keys.init(own, new char[0]);
        final SSLContext context = SSLContext.getInstance("TLS");
        context.init(keys.getKeyManagers(), trust.getTrustManagers(), null);
        return HttpClient.newBuilder().sslContext(context).build();
    }
}
