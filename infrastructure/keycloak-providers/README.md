# Add-ons for Keycloak

`apple-identity-provider-1.18.0.jar`: "Sign in with Apple", which Keycloak itself does not have (K-49).

- Source: <https://github.com/klausbetz/apple-identity-provider-keycloak>, release 1.18.0 (27 November 2026), Apache License 2.0 (`LICENSE`).
- SHA-256: `f9ebd7f211dbadf6816b3291aced0f5e9cee2fd136145ce052c57ca84696380c`, as GitHub shows for the release.
- Read in full on 2026-12-30, and compiled again from the source of that release against our Keycloak: every class holds the same code. It calls only `appleid.apple.com`.
- For Keycloak 26.7.0 and newer. It uses inner parts of Keycloak, so with every Keycloak update: look at the add-on's table of versions and run `KeycloakTests`, which sign in through it with a stand-in for Apple.
- A new version: read what changed, replace the file, and change its name in both `docker-compose.yml` files and `KeycloakTests.cs`.

It does nothing until `infrastructure/server/apple-sign-in.sh on`.
