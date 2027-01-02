package odc.validation;

import static org.junit.jupiter.api.Assertions.assertFalse;
import static org.junit.jupiter.api.Assertions.assertThrows;
import static org.junit.jupiter.api.Assertions.assertTrue;

import java.net.InetAddress;
import java.net.UnknownHostException;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.ValueSource;

/** The addresses a list, a certificate or a signature may lead to. Literal addresses only: nothing is resolved. */
class PublicAddressesTest {
    @ParameterizedTest
    @ValueSource(strings = {"1.1.1.1", "100.128.0.1", "172.32.0.1", "192.0.1.1", "2606:4700:4700::1111", "2a00:1450::1"})
    void admitsPublicOnes(final String address) throws UnknownHostException {
        assertTrue(PublicAddresses.isPublic(InetAddress.getByName(address)));
    }

    @ParameterizedTest
    @ValueSource(strings = {
        "0.0.0.0", "10.1.2.3", "100.64.0.1", "127.0.0.1", "169.254.169.254", "172.16.0.1", "172.31.255.255", "192.0.2.1", "192.168.1.1",
        "198.18.0.1", "203.0.113.5", "224.0.0.1", "255.255.255.255", "::", "::1", "::ffff:127.0.0.1", "64:ff9b::a00:1", "fc00::1", "fe80::1",
        "ff02::1", "2001::1", "2001:db8::1", "2002:7f00:1::", "3fff::1"
    })
    void refusesSpecialOnes(final String address) throws UnknownHostException {
        assertFalse(PublicAddresses.isPublic(InetAddress.getByName(address)));
    }

    @Test
    void refusesAPortThatIsNotOfTheWeb() {
        assertThrows(UnknownHostException.class, () -> new PublicAddresses().resolve("1.1.1.1", 8080));
    }

    @Test
    void refusesANameThatLeadsInside() {
        assertThrows(UnknownHostException.class, () -> new PublicAddresses().resolve("127.0.0.1", 443));
    }
}
