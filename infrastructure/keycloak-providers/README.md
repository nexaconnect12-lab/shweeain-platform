# Add-ons for Keycloak

`apple-identity-provider-1.18.0.jar`: "Sign in with Apple", which Keycloak itself does not have (K-49).

- Source: <https://github.com/klausbetz/apple-identity-provider-keycloak>, release 1.18.0 (27 November 2026), Apache License 2.0 (`LICENSE`).
- SHA-256: `f9ebd7f211dbadf6816b3291aced0f5e9cee2fd136145ce052c57ca84696380c`, as GitHub shows for the release.
- Read in full on 2026-12-30, and compiled again from the source of that release against our Keycloak: every class holds the same code. It calls only `appleid.apple.com`.
- For Keycloak 26.7.0 and newer. It uses inner parts of Keycloak, so with every Keycloak update: look at the add-on's table of versions and run `KeycloakTests`, which sign in through it with a stand-in for Apple.
- A new version: read what changed, replace the file, and change its name in both `docker-compose.yml` files and `KeycloakTests.cs`.

It does nothing until `infrastructure/server/apple-sign-in.sh on`.

`end-apple-sign-in-1.0.0.jar`: our own, ends a person's sign-in at Apple when the account is deleted, as Apple asks of apps.

- Source: `end-apple-sign-in/`, also inside the file; a test compares the two. Build: `bash end-apple-sign-in/build.sh <folder with javac>` (needs Docker).
- SHA-256: `5355fb1d261af563913d2a3d8b192cbd3a3d8438c86196c32f27f5873cffd664`.
- It calls only `https://appleid.apple.com/auth/revoke`, once for each deleted account that was connected to Apple. If Apple cannot be reached, the account stays and the deletion is tried again; if Apple refuses, the account is deleted all the same (see Keycloak's log). While Apple sign-in is switched off, an Apple that cannot be reached does not hold a deletion up.
- After a Keycloak update: build it again and run `KeycloakTests`.
