package odc.validation;

import java.net.Inet4Address;
import java.net.Inet6Address;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.UnknownHostException;
import java.util.ArrayList;
import java.util.List;
import java.util.Set;
import org.apache.hc.client5.http.DnsResolver;

/**
 * Resolves the names a list, a certificate or a signature gives, and answers with public addresses only: one that leads to this
 * machine, to the operator's network or to a cloud's metadata is refused here, after the name was resolved, so the connection
 * goes to the very address that was looked at. What {@code PublicAddresses} of the cabinet does for its own requests. Redirects
 * come through here too.
 */
final class PublicAddresses implements DnsResolver {
    /** The ports of http and https; the firewall of the stack opens no other. */
    private static final Set<Integer> PORTS = Set.of(80, 443);

    @Override
    public InetAddress[] resolve(final String host) throws UnknownHostException {
        final List<InetAddress> found = new ArrayList<>();
        for (final InetAddress address : InetAddress.getAllByName(host)) {
            if (isPublic(address)) {
                found.add(address);
            }
        }

        if (found.isEmpty()) {
            throw new UnknownHostException("The name leads to no public address.");
        }

        return found.toArray(InetAddress[]::new);
    }

    @Override
    public List<InetSocketAddress> resolve(final String host, final int port) throws UnknownHostException {
        if (!PORTS.contains(port)) {
            throw new UnknownHostException("The port is not one of the web's.");
        }

        final List<InetSocketAddress> found = new ArrayList<>();
        for (final InetAddress address : resolve(host)) {
            found.add(new InetSocketAddress(address, port));
        }

        return found;
    }

    @Override
    public String resolveCanonicalHostname(final String host) {
        // Only asked for by sign-ins that never happen here.
        return host;
    }

    /**
     * Whether an address belongs to the public internet.
     *
     * @param address the address
     * @return {@code false} for every special one
     */
    static boolean isPublic(final InetAddress address) {
        final byte[] bytes = address.getAddress();
        if (address instanceof Inet4Address) {
            return isPublicV4(bytes);
        }

        return address instanceof Inet6Address && isPublicV6(bytes);
    }

    private static boolean isPublicV4(final byte[] bytes) {
        final int first = bytes[0] & 0xff;
        final int second = bytes[1] & 0xff;
        final int third = bytes[2] & 0xff;
        return switch (first) {
            case 0, 10, 127 -> false;
            case 100 -> second < 64 || second > 127;
            case 169 -> second != 254;
            case 172 -> second < 16 || second > 31;
            case 192 -> second != 168 && !(second == 0 && (third == 0 || third == 2)) && !(second == 88 && third == 99);
            case 198 -> second != 18 && second != 19 && !(second == 51 && third == 100);
            case 203 -> !(second == 0 && third == 113);
            default -> first < 224;
        };
    }

    private static boolean isPublicV6(final byte[] bytes) {
        final int first = (bytes[0] & 0xff) << 8 | bytes[1] & 0xff;
        final int second = (bytes[2] & 0xff) << 8 | bytes[3] & 0xff;

        // Only 2000::/3 is given out. Inside it: 2001::/23 (Teredo and other protocols), 2001:db8::/32 and 3fff::/20
        // (documentation), 2002::/16 (6to4, which holds an IPv4 address of anybody's choice).
        return (first & 0xe000) == 0x2000
                && !(first == 0x2001 && (second < 0x0200 || second == 0x0db8))
                && first != 0x2002
                && !(first == 0x3fff && second < 0x1000);
    }
}
