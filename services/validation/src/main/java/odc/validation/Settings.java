package odc.validation;

import java.nio.file.Files;
import java.nio.file.InvalidPathException;
import java.nio.file.Path;
import java.time.Duration;
import java.util.LinkedHashSet;
import java.util.Map;
import java.util.Set;

/**
 * The settings, read from the environment by the names every service of the cabinet uses: {@code Tls:KeyPath} is the variable
 * {@code Tls__KeyPath}, and a list is numbered ({@code Tls__AllowedClients__0}).
 *
 * @param port                the port of the service
 * @param certificatePath     the certificate the service shows (PEM)
 * @param keyPath             its private key (PEM, PKCS#8)
 * @param clientAuthorityPath the authority that issues the clients' certificates (PEM)
 * @param allowedClients      the common names that are let in
 * @param listFolder          the folder that keeps the trusted lists
 * @param anchorsPath         the certificates of the Official Journal, or {@code null} for those built in
 * @param refreshEvery        how often the lists are asked for again
 * @param longestListAge      how old the last whole refresh may be while the service still answers
 * @param concurrent          validations at once
 * @param deadline            how long one may take
 * @param maxFileBytes        the largest body: the signed file and its original together
 * @param fontFolder          the folder with the fonts of the PDF report
 */
public record Settings(
        int port,
        Path certificatePath,
        Path keyPath,
        Path clientAuthorityPath,
        Set<String> allowedClients,
        Path listFolder,
        Path anchorsPath,
        Duration refreshEvery,
        Duration longestListAge,
        int concurrent,
        Duration deadline,
        long maxFileBytes,
        Path fontFolder) {
    /** The most names a list of clients is read for. */
    private static final int MAX_CLIENTS = 16;

    /**
     * Reads the settings.
     *
     * @param environment the variables
     * @return the settings
     * @throws SettingsException when one is missing or cannot be used
     */
    public static Settings read(final Map<String, String> environment) throws SettingsException {
        final Duration refresh = Duration.ofHours(number(environment, "Lists:RefreshHours", 6, 1, 24));
        final Duration longest = Duration.ofHours(number(environment, "Lists:MaxAgeHours", 72, 2, 720));
        if (longest.compareTo(refresh) <= 0) {
            throw new SettingsException("Lists:MaxAgeHours must be longer than Lists:RefreshHours.");
        }

        final String anchors = text(environment, "Lists:AnchorsPath", "");
        return new Settings(
                (int) number(environment, "Port", 8443, 1, 65535),
                file(environment, "Tls:CertificatePath"),
                file(environment, "Tls:KeyPath"),
                file(environment, "Tls:ClientAuthorityPath"),
                clients(environment),
                path("Lists:Folder", text(environment, "Lists:Folder", "/var/cache/odc/lists")),
                anchors.isEmpty() ? null : file(environment, "Lists:AnchorsPath"),
                refresh,
                longest,
                (int) number(environment, "Validation:Concurrent", 2, 1, 16),
                Duration.ofSeconds(number(environment, "Validation:DeadlineSeconds", 40, 5, 300)),
                number(environment, "Validation:MaxMegabytes", 100, 1, 200) * 1024 * 1024,
                path("Reports:FontFolder", text(environment, "Reports:FontFolder", "/usr/share/fonts/truetype/liberation")));
    }

    /**
     * Reads a text, without the white space around it.
     *
     * @param environment the variables
     * @param name        the setting, with colons
     * @param otherwise   what stands without it
     * @return the value
     */
    static String text(final Map<String, String> environment, final String name, final String otherwise) {
        final String value = environment.get(name.replace(":", "__"));
        return value == null || value.isBlank() ? otherwise : value.strip();
    }

    /**
     * Reads a whole number.
     *
     * @param environment the variables
     * @param name        the setting, with colons
     * @param otherwise   what stands without it
     * @param least       the least it may be
     * @param most        the most it may be
     * @return the number
     * @throws SettingsException when it is no number or outside the limits
     */
    static long number(final Map<String, String> environment, final String name, final long otherwise, final long least, final long most)
            throws SettingsException {
        final long value;
        try {
            value = Long.parseLong(text(environment, name, Long.toString(otherwise)));
        } catch (NumberFormatException wrong) {
            throw new SettingsException(name + " is not a whole number.");
        }

        if (value < least || value > most) {
            throw new SettingsException(name + " must be from " + least + " to " + most + ".");
        }

        return value;
    }

    private static Set<String> clients(final Map<String, String> environment) {
        final Set<String> names = new LinkedHashSet<>();
        for (int i = 0; i < MAX_CLIENTS; i++) {
            final String name = text(environment, "Tls:AllowedClients:" + i, "");
            if (!name.isEmpty()) {
                names.add(name);
            }
        }

        // The web process alone imports documents.
        return names.isEmpty() ? Set.of("odc-web") : Set.copyOf(names);
    }

    private static Path file(final Map<String, String> environment, final String name) throws SettingsException {
        final String value = text(environment, name, "");
        if (value.isEmpty()) {
            throw new SettingsException(name + " is missing.");
        }

        final Path path = path(name, value);
        if (!Files.isReadable(path)) {
            throw new SettingsException(name + " names a file the service cannot read.");
        }

        return path;
    }

    private static Path path(final String name, final String value) throws SettingsException {
        try {
            return Path.of(value);
        } catch (InvalidPathException wrong) {
            throw new SettingsException(name + " is no path.");
        }
    }
}
