package odc.validation;

import eu.europa.esig.dss.service.http.commons.CommonsDataLoader;
import eu.europa.esig.dss.service.http.commons.CommonsHttpClientResponseHandler;
import eu.europa.esig.dss.spi.client.http.Protocol;
import java.util.List;
import org.apache.hc.client5.http.config.ConnectionConfig;
import org.apache.hc.client5.http.impl.io.PoolingHttpClientConnectionManager;
import org.apache.hc.client5.http.impl.io.PoolingHttpClientConnectionManagerBuilder;
import org.apache.hc.client5.http.io.HttpClientConnectionManager;
import org.apache.hc.core5.util.Timeout;

/**
 * The only way out of the service: DSS's loader held to http and https on public addresses ({@link PublicAddresses}), with
 * limits of time and size and without the proxy of the system. Everything DSS fetches, the lists, missing certificates, the
 * answers about revocation and signature policies, goes through one of these; its default loaders are never used.
 */
final class PublicDataLoader extends CommonsDataLoader {
    private static final long serialVersionUID = 1L;

    /** How long a connection may take, in milliseconds. */
    private static final int CONNECT = 5_000;

    /**
     * Creates the loader.
     *
     * @param seconds  how long one exchange may take
     * @param maxBytes the largest answer
     */
    PublicDataLoader(final int seconds, final long maxBytes) {
        setAcceptedProtocols(List.of(Protocol.HTTP, Protocol.HTTPS));
        setUseSystemProperties(false);
        setTimeoutConnection(CONNECT);
        setTimeoutConnectionRequest(CONNECT);
        setTimeoutResponse(seconds * 1000);
        setTimeoutSocket(seconds * 1000);
        setTimeoutRequest(seconds * 1000);
        final CommonsHttpClientResponseHandler answers = new CommonsHttpClientResponseHandler();
        answers.setMaxInputSize(maxBytes);
        setHttpClientResponseHandler(answers);
    }

    /** DSS's own, but for the resolver: the loader has no setting for one. */
    @Override
    protected HttpClientConnectionManager getConnectionManager() {
        final PoolingHttpClientConnectionManager manager = PoolingHttpClientConnectionManagerBuilder.create()
                .setDnsResolver(new PublicAddresses())
                .setTlsSocketStrategy(getTlsSocketStrategy())
                .setDefaultSocketConfig(getSocketConfig())
                .setMaxConnTotal(getConnectionsMaxTotal())
                .setMaxConnPerRoute(getConnectionsMaxPerRoute())
                .build();
        manager.setDefaultConnectionConfig(ConnectionConfig.custom().setConnectTimeout(Timeout.ofMilliseconds(CONNECT)).build());
        return manager;
    }
}
