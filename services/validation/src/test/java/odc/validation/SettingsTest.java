package odc.validation;

import static org.junit.jupiter.api.Assertions.assertEquals;
import static org.junit.jupiter.api.Assertions.assertThrows;
import static org.junit.jupiter.api.Assertions.assertTrue;

import java.nio.file.Files;
import java.nio.file.Path;
import java.util.HashMap;
import java.util.Map;
import java.util.Set;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.io.TempDir;

/** What the start takes and refuses. */
class SettingsTest {
    @TempDir
    private Path folder;

    private final Map<String, String> environment = new HashMap<>();

    @BeforeEach
    void prepare() throws Exception {
        final String file = Files.writeString(folder.resolve("file.pem"), "x").toString();
        environment.put("Tls__CertificatePath", file);
        environment.put("Tls__KeyPath", file);
        environment.put("Tls__ClientAuthorityPath", file);
    }

    @Test
    void hasDefaults() throws SettingsException {
        final Settings settings = Settings.read(environment);
        assertEquals(8443, settings.port());
        assertEquals(Set.of("odc-web"), settings.allowedClients());
        assertEquals(2, settings.concurrent());
    }

    @Test
    void readsTheClients() throws SettingsException {
        environment.put("Tls__AllowedClients__0", "odc-web");
        environment.put("Tls__AllowedClients__1", "odc-one");
        assertEquals(Set.of("odc-web", "odc-one"), Settings.read(environment).allowedClients());
    }

    @Test
    void refusesAMissingCertificate() {
        environment.remove("Tls__KeyPath");
        assertTrue(assertThrows(SettingsException.class, () -> Settings.read(environment)).getMessage().contains("Tls:KeyPath"));
    }

    @Test
    void refusesANumberOutsideItsLimits() {
        environment.put("Validation__Concurrent", "0");
        assertThrows(SettingsException.class, () -> Settings.read(environment));
    }

    @Test
    void refusesListsThatAgeBeforeTheyAreRefreshed() {
        environment.put("Lists__RefreshHours", "24");
        environment.put("Lists__MaxAgeHours", "24");
        assertThrows(SettingsException.class, () -> Settings.read(environment));
    }

    @Test
    void hasTheCertificatesOfTheOfficialJournal() throws SettingsException {
        assertEquals(6, TrustedLists.builtInAnchors().size());
    }
}
