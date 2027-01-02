package odc.validation;

import com.sun.net.httpserver.HttpExchange;
import com.sun.net.httpserver.HttpsConfigurator;
import com.sun.net.httpserver.HttpsExchange;
import com.sun.net.httpserver.HttpsParameters;
import com.sun.net.httpserver.HttpsServer;
import java.io.IOException;
import java.io.InputStream;
import java.net.InetSocketAddress;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.KeyStore;
import java.security.cert.Certificate;
import java.security.cert.X509Certificate;
import java.time.Duration;
import java.util.Date;
import java.util.List;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.Semaphore;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;
import java.util.regex.Pattern;
import javax.net.ssl.KeyManagerFactory;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLParameters;
import javax.net.ssl.SSLPeerUnverifiedException;
import javax.net.ssl.TrustManagerFactory;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.slf4j.MDC;

/**
 * The one way in: HTTPS with a client's certificate on one port, by the server of the JDK (HTTP/1.1: it knows no newer version,
 * and a request of this service carries one file and waits for one answer). Every request passes the gate first, those about the
 * health too.
 */
final class ValidationServer {
    private static final Logger LOG = LoggerFactory.getLogger(ValidationServer.class);
    private static final Pattern TRACE = Pattern.compile("[0-9a-f]{32}");
    private static final char[] NO_PASSWORD = new char[0];

    /** Requests read or answered at once; only {@code Validation:Concurrent} of them hold a file. */
    private static final int THREADS = 16;

    private final HttpsServer server;
    private final ClientGate gate;
    private final TrustedLists lists;
    private final FileValidation validation;
    private final Semaphore places;
    private final Duration deadline;
    private final long maxBytes;
    private final ExecutorService requests = Executors.newFixedThreadPool(THREADS, work -> daemon(work, "request"));
    private final ExecutorService validations = Executors.newCachedThreadPool(work -> daemon(work, "validation"));

    /**
     * Binds the port.
     *
     * @param settings   the settings
     * @param lists      the trusted lists, whose age is the readiness
     * @param validation what validates a file
     * @throws SettingsException when a certificate or the key cannot be used
     * @throws IOException       when the port is taken
     */
    ValidationServer(final Settings settings, final TrustedLists lists, final FileValidation validation) throws SettingsException, IOException {
        this.lists = lists;
        this.validation = validation;
        places = new Semaphore(settings.concurrent());
        deadline = settings.deadline();
        maxBytes = settings.maxFileBytes();

        final List<X509Certificate> authorities = PemFiles.certificates(settings.clientAuthorityPath(), "Tls:ClientAuthorityPath");
        if (authorities.size() != 1) {
            throw new SettingsException("Tls:ClientAuthorityPath must hold one certificate.");
        }

        gate = new ClientGate(authorities.get(0), settings.allowedClients());
        final SSLContext context = contextOf(settings, authorities.get(0));
        server = HttpsServer.create(new InetSocketAddress(settings.port()), 0);
        server.setHttpsConfigurator(new HttpsConfigurator(context) {
            @Override
            public void configure(final HttpsParameters parameters) {
                final SSLParameters wanted = getSSLContext().getDefaultSSLParameters();
                wanted.setProtocols(new String[] {"TLSv1.3", "TLSv1.2"});
                wanted.setNeedClientAuth(true);
                parameters.setSSLParameters(wanted);
            }
        });
        server.setExecutor(requests);
        server.createContext("/", this::handle);
    }

    /** Opens the port. */
    void start() {
        server.start();
    }

    /** Closes the port; a validation under way has two seconds to be answered. */
    void stop() {
        server.stop(2);
        requests.shutdownNow();
        validations.shutdownNow();
    }

    /**
     * The port in use.
     *
     * @return the port, also when the setting was 0 (the tests)
     */
    int port() {
        return server.getAddress().getPort();
    }

    private void handle(final HttpExchange exchange) throws IOException {
        final String trace = exchange.getRequestHeaders().getFirst(Protocol.TRACE);
        if (trace != null && TRACE.matcher(trace).matches()) {
            MDC.put(ClefEncoder.TRACE, trace);
        }

        // Closed after the catch: an exchange that is closed already takes no status.
        try (exchange) {
            admit(exchange);
        } finally {
            MDC.clear();
        }
    }

    private void admit(final HttpExchange exchange) throws IOException {
        try {
            if (gate.admit(certificateOf(exchange), new Date()) == null) {
                LOG.warn("A client that is not one of the allowed was turned away");
                refuse(exchange, 403, null);
                return;
            }

            route(exchange);
        } catch (RuntimeException failure) {
            LOG.error("A request failed", failure);
            if (exchange.getResponseCode() < 0) {
                refuse(exchange, 500, Protocol.FAILED);
            }
        }
    }

    private void route(final HttpExchange exchange) throws IOException {
        final String path = exchange.getRequestURI().getPath();
        final String method = exchange.getRequestMethod();
        final String expected = Protocol.VALIDATIONS.equals(path) ? "POST" : "GET";
        if (!Protocol.VALIDATIONS.equals(path) && !Protocol.LIVE.equals(path) && !Protocol.READY.equals(path)) {
            refuse(exchange, 404, null);
        } else if (!expected.equals(method)) {
            exchange.getResponseHeaders().set("Allow", expected);
            refuse(exchange, 405, null);
        } else if (Protocol.LIVE.equals(path)) {
            exchange.sendResponseHeaders(200, -1);
        } else if (Protocol.READY.equals(path)) {
            if (lists.usableSince() == null) {
                retryLater(exchange, Protocol.LISTS_UNAVAILABLE, 60);
            } else {
                exchange.sendResponseHeaders(200, -1);
            }
        } else {
            validate(exchange);
        }
    }

    private void validate(final HttpExchange exchange) throws IOException {
        final long length = numberOf(exchange, "Content-Length");
        final long signedLength = numberOf(exchange, Protocol.SIGNED_LENGTH);
        if (length < 0) {
            refuse(exchange, 411, Protocol.INVALID_REQUEST);
        } else if (length > maxBytes) {
            // Up to twice the limit the body is read, so the client learns why; a larger one ends with the connection.
            if (length <= 2 * maxBytes) {
                discard(exchange, length);
            }

            refuse(exchange, 413, null);
        } else if (signedLength < 1 || signedLength > length) {
            discard(exchange, length);
            refuse(exchange, 400, Protocol.INVALID_REQUEST);
        } else if (lists.usableSince() == null) {
            discard(exchange, length);
            retryLater(exchange, Protocol.LISTS_UNAVAILABLE, 60);
        } else if (!places.tryAcquire()) {
            // The body is read and thrown away, never kept: what waits holds no memory here.
            discard(exchange, length);
            retryLater(exchange, Protocol.BUSY, 10);
        } else {
            run(exchange, (int) signedLength, (int) (length - signedLength));
        }
    }

    private void run(final HttpExchange exchange, final int signedLength, final int originalLength) throws IOException {
        final long started = System.nanoTime();
        final Future<ValidationResult> work;
        boolean isGiven = false;
        try {
            final InputStream body = exchange.getRequestBody();
            final byte[] signed = body.readNBytes(signedLength);
            final byte[] original = originalLength == 0 ? null : body.readNBytes(originalLength);
            if (signed.length != signedLength || original != null && original.length != originalLength) {
                refuse(exchange, 400, Protocol.INVALID_REQUEST);
                return;
            }

            // The work gives its place back itself: one that outlived its deadline still holds its memory and a processor.
            final String trace = MDC.get(ClefEncoder.TRACE);
            work = validations.submit(() -> {
                try {
                    if (trace != null) {
                        MDC.put(ClefEncoder.TRACE, trace);
                    }

                    return validation.validate(signed, original);
                } finally {
                    MDC.clear();
                    places.release();
                }
            });
            isGiven = true;
        } finally {
            if (!isGiven) {
                places.release();
            }
        }

        answer(exchange, work, started);
    }

    private void answer(final HttpExchange exchange, final Future<ValidationResult> work, final long started) throws IOException {
        String outcome = "done";
        int found = 0;
        try {
            final ValidationResult result = work.get(deadline.toMillis(), TimeUnit.MILLISECONDS);
            found = result.signatures().size();
            final byte[] json = Json.write(result.toJson()).getBytes(StandardCharsets.UTF_8);
            exchange.getResponseHeaders().set("Content-Type", "application/json");
            exchange.sendResponseHeaders(200, json.length);
            exchange.getResponseBody().write(json);
        } catch (TimeoutException late) {
            work.cancel(true);
            outcome = Protocol.TOO_SLOW;
            refuse(exchange, 422, outcome);
        } catch (InterruptedException stopping) {
            Thread.currentThread().interrupt();
            outcome = Protocol.BUSY;
            retryLater(exchange, outcome, 10);
        } catch (ExecutionException failure) {
            outcome = failure.getCause() instanceof Refusal refusal ? refusal.outcome() : Protocol.FAILED;
            if (Protocol.FAILED.equals(outcome)) {
                LOG.warn("DSS could not finish with a file", failure.getCause());
            }

            if (Protocol.LISTS_UNAVAILABLE.equals(outcome)) {
                retryLater(exchange, outcome, 60);
            } else {
                refuse(exchange, 422, outcome);
            }
        } finally {
            LOG.atInfo()
                    .addKeyValue("Outcome", outcome)
                    .addKeyValue("Signatures", found)
                    .addKeyValue("Elapsed", TimeUnit.NANOSECONDS.toMillis(System.nanoTime() - started))
                    .log("A validation ended");
        }
    }

    /**
     * Reads a body of an allowed length to its end before its request is refused. The server of the JDK closes the connection
     * over bytes nobody read, and the answer is lost with it while the client still sends: found live, where two of six
     * requests at once got no answer at all instead of "busy".
     */
    private static void discard(final HttpExchange exchange, final long length) throws IOException {
        final InputStream body = exchange.getRequestBody();
        final byte[] buffer = new byte[64 * 1024];
        long left = length;
        while (left > 0) {
            final int read = body.read(buffer, 0, (int) Math.min(buffer.length, left));
            if (read < 0) {
                return;
            }

            left -= read;
        }
    }

    private static void retryLater(final HttpExchange exchange, final String outcome, final int seconds) throws IOException {
        exchange.getResponseHeaders().set("Retry-After", Integer.toString(seconds));
        refuse(exchange, 503, outcome);
    }

    private static void refuse(final HttpExchange exchange, final int status, final String outcome) throws IOException {
        if (outcome != null) {
            exchange.getResponseHeaders().set(Protocol.OUTCOME, outcome);
        }

        exchange.sendResponseHeaders(status, -1);
    }

    /** A whole number of a header, or -1 when it is missing, repeated or anything else. */
    private static long numberOf(final HttpExchange exchange, final String name) {
        final List<String> values = exchange.getRequestHeaders().get(name);
        if (values == null || values.size() != 1 || !values.get(0).matches("[0-9]{1,12}")) {
            return -1;
        }

        return Long.parseLong(values.get(0));
    }

    private static X509Certificate certificateOf(final HttpExchange exchange) {
        try {
            final Certificate[] chain = ((HttpsExchange) exchange).getSSLSession().getPeerCertificates();
            return chain.length > 0 && chain[0] instanceof X509Certificate certificate ? certificate : null;
        } catch (SSLPeerUnverifiedException none) {
            return null;
        }
    }

    private static SSLContext contextOf(final Settings settings, final X509Certificate authority) throws SettingsException {
        try {
            final KeyStore own = KeyStore.getInstance("PKCS12");
            own.load(null, null);
            own.setKeyEntry(
                    "service",
                    PemFiles.key(settings.keyPath(), "Tls:KeyPath"),
                    NO_PASSWORD,
                    PemFiles.certificates(settings.certificatePath(), "Tls:CertificatePath").toArray(Certificate[]::new));
            final KeyManagerFactory keys = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm());
            keys.init(own, NO_PASSWORD);

            // The configured authority alone: a handshake with a certificate of another one fails, whatever the system trusts.
            final KeyStore trusted = KeyStore.getInstance("PKCS12");
            trusted.load(null, null);
            trusted.setCertificateEntry("authority", authority);
            final TrustManagerFactory trust = TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm());
            trust.init(trusted);

            final SSLContext context = SSLContext.getInstance("TLS");
            context.init(keys.getKeyManagers(), trust.getTrustManagers(), null);
            return context;
        } catch (GeneralSecurityException | IOException unusable) {
            throw new SettingsException("The certificate and the key of the service (Tls:CertificatePath, Tls:KeyPath) cannot be used together.");
        }
    }

    private static Thread daemon(final Runnable work, final String name) {
        final Thread thread = new Thread(work, name);
        thread.setDaemon(true);
        return thread;
    }
}
