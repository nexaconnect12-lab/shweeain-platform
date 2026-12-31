package com.toheain.keycloak;

import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.KeyFactory;
import java.security.Signature;
import java.security.spec.PKCS8EncodedKeySpec;
import java.time.Instant;
import java.util.Base64;
import java.util.Map;
import org.apache.http.client.config.RequestConfig;
import org.jboss.logging.Logger;
import org.keycloak.Config;
import org.keycloak.events.Event;
import org.keycloak.events.EventListenerProvider;
import org.keycloak.events.EventListenerProviderFactory;
import org.keycloak.events.admin.AdminEvent;
import org.keycloak.http.simple.SimpleHttp;
import org.keycloak.models.FederatedIdentityModel;
import org.keycloak.models.IdentityProviderModel;
import org.keycloak.models.KeycloakSession;
import org.keycloak.models.KeycloakSessionFactory;
import org.keycloak.models.UserModel;
import org.keycloak.representations.AccessTokenResponse;
import org.keycloak.util.JsonSerialization;

/**
 * Ends the person's "Sign in with Apple" at Apple when their account here is deleted, as Apple asks of apps (K-49).
 * Works for every way an account is deleted, and Apple's token stays inside Keycloak.
 *
 * <p>When Apple cannot be reached the deletion fails and is tried again (Core.Api does so by itself): without the account
 * the token would be gone. When Apple refuses, trying again would not help, so the deletion goes on.
 */
public final class EndAppleSignIn implements EventListenerProviderFactory, EventListenerProvider {
    private static final Logger LOG = Logger.getLogger(EndAppleSignIn.class);
    private static final String APPLE = "apple";
    private static final String ISSUER = "https://appleid.apple.com";
    private static final int TIMEOUT_MS = 5_000;

    @Override
    public void postInit(KeycloakSessionFactory factory) {
        factory.register(event -> {
            if (event instanceof UserModel.UserPreRemovedEvent removed) {
                end(removed);
            }
        });
    }

    private static void end(UserModel.UserPreRemovedEvent removed) {
        KeycloakSession session = removed.getKeycloakSession();
        String user = removed.getUser().getId();
        FederatedIdentityModel link = session.users().getFederatedIdentity(removed.getRealm(), removed.getUser(), APPLE);
        if (link == null) {
            return;
        }

        IdentityProviderModel apple = session.identityProviders().getByAlias(APPLE);
        String token = tokenOf(link);
        if (apple == null || token == null) {
            LOG.warnf("Account %s: Apple gave no token to end its sign-in with; the person can end it in the Apple account.", user);
            return;
        }

        int status;
        try {
            Map<String, String> config = apple.getConfig();
            status = SimpleHttp.create(session)
                .withRequestConfig(RequestConfig.custom().setConnectTimeout(TIMEOUT_MS).setConnectionRequestTimeout(TIMEOUT_MS).setSocketTimeout(TIMEOUT_MS).build())
                .doPost(ISSUER + "/auth/revoke")
                .param("client_id", config.get("clientId"))
                .param("client_secret", clientSecret(config))
                .param("token", token)
                .param("token_type_hint", "refresh_token")
                .asStatus();
        } catch (IOException e) {
            // Only the kind of error: never a token in the log.
            status = 0;
            LOG.warnf("Account %s: Apple cannot be reached (%s).", user, e.getClass().getSimpleName());
        } catch (GeneralSecurityException | IllegalArgumentException e) {
            LOG.errorf("Account %s: the key for Apple cannot be read (%s); its sign-in is not ended.", user, e.getClass().getSimpleName());
            return;
        }

        if (status == 200) {
            LOG.infof("Account %s: the sign-in at Apple is ended.", user);
        } else if (apple.isEnabled() && (status == 0 || status == 429 || status >= 500)) {
            throw new IllegalStateException("Apple did not answer (" + status + "); the account is kept until the next try.");
        } else {
            LOG.errorf("Account %s: Apple refused to end its sign-in (%d).", user, status);
        }
    }

    /** The refresh token of the last sign-in, or null for somebody who has not signed in since tokens are kept. */
    private static String tokenOf(FederatedIdentityModel link) {
        try {
            String kept = link.getToken();
            return kept == null || kept.isBlank() ? null : JsonSerialization.readValue(kept, AccessTokenResponse.class).getRefreshToken();
        } catch (IOException e) {
            return null;
        }
    }

    /** What Apple takes as our password: a short statement signed with the team's key. */
    private static String clientSecret(Map<String, String> config) throws GeneralSecurityException, IOException {
        long now = Instant.now().getEpochSecond();
        String head = part(Map.of("alg", "ES256", "kid", config.get("keyId")));
        String body = part(Map.of("iss", config.get("teamId"), "sub", config.get("clientId"), "aud", ISSUER, "iat", now, "exp", now + 300));
        Signature signature = Signature.getInstance("SHA256withECDSAinP1363Format");
        signature.initSign(KeyFactory.getInstance("EC").generatePrivate(new PKCS8EncodedKeySpec(Base64.getDecoder().decode(config.get("clientSecret")))));
        signature.update((head + "." + body).getBytes(StandardCharsets.US_ASCII));
        return head + "." + body + "." + Base64.getUrlEncoder().withoutPadding().encodeToString(signature.sign());
    }

    private static String part(Map<String, Object> claims) throws IOException {
        return Base64.getUrlEncoder().withoutPadding().encodeToString(JsonSerialization.writeValueAsBytes(claims));
    }

    @Override
    public EventListenerProvider create(KeycloakSession session) {
        return this;
    }

    @Override
    public String getId() {
        return "end-apple-sign-in";
    }

    @Override
    public void init(Config.Scope config) {
    }

    @Override
    public void onEvent(Event event) {
    }

    @Override
    public void onEvent(AdminEvent event, boolean includeRepresentation) {
    }

    @Override
    public void close() {
    }
}
