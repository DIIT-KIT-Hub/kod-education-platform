package odc.validation;

import java.util.Map;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/**
 * The start of the European validation service: reads the settings, loads the certificates, opens the port and begins to load
 * the trusted lists. Whatever it refuses ends the process with exit code 2, as the other services of the cabinet do.
 */
public final class Main {
    /** The exit code of a start the settings do not allow. */
    private static final int REFUSED = 2;

    private Main() {
    }

    /**
     * Starts the service.
     *
     * @param arguments none are read
     */
    public static void main(final String[] arguments) {
        // Read once, by the first use of the JDK's server: a request is read and an answer written within these seconds, and
        // what it did not read of a refused body is not waited for.
        System.setProperty("sun.net.httpserver.maxReqTime", "90");
        System.setProperty("sun.net.httpserver.maxRspTime", "300");
        System.setProperty("sun.net.httpserver.idleInterval", "60");
        System.setProperty("jdk.httpserver.maxConnections", "64");

        final Map<String, String> environment = System.getenv();
        LogFile.configure(environment);
        final Logger log = LoggerFactory.getLogger(Main.class);

        final ValidationServer server;
        try {
            final Settings settings = Settings.read(environment);
            final TrustedLists lists = new TrustedLists(settings);
            server = new ValidationServer(settings, lists, new DocumentValidation(lists, new PdfReport(settings.fontFolder())));
            server.start();
            lists.start();
            Runtime.getRuntime().addShutdownHook(new Thread(() -> {
                server.stop();
                lists.stop();
            }, "shutdown"));
            log.info("The European validation service listens on port {}", settings.port());
        } catch (SettingsException refused) {
            // Its message is written for the operator and names no content of a file.
            log.error("The service does not start: {}", refused.getMessage());
            System.exit(REFUSED);
        } catch (Exception failure) {
            log.error("The service does not start: {}", failure.getClass().getName());
            System.exit(1);
        }
    }
}
