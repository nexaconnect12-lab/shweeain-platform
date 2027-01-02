# ADR-0034 Map in the app: OneMap pictures, ads at their 150 m square
Status: **Accepted** (owner's "Build the map", 2027-01-02)

**Context:** Testers did not like leaving the app to see a station on a map, and the owner wants the ads on a map (K-66). A map must not undo the rule that an ad never shows the exact home (T-23, T-31).

**Decision:**
- Search returns `approximateLocation` (the centre of the public 150 m grid cell, which is all it stores) and the position of the nearest station. Landed houses, shophouses and "other" property get `null`: their ads name only the town, and a square would say more.
- The app draws with `flutter_map` (BSD-3-Clause) and the map pictures of OneMap (Singapore Land Authority), light and dark, with its logo and notice on every map. No key, no account, no location permission. The addresses can be changed with `SHWEEAIN_MAP_TILES` and `SHWEEAIN_MAP_TILES_DARK` when the app is built.
- An ad shows a small map: a circle around the square and the station. The results map shows up to 50 rooms, each with its price and what the price is for; icons that would cover each other become one. A tap shows a card, a tap on the card opens the ad. "Search this area" uses the `viewport` filter.
- The large map of an ad (owner, 2027-01-02) highlights that ad ("This room", its price, a colour of its own, always on top) and shows all other rooms in sight, whatever was searched for last, with the icons, groups and card of the results map; rooms that the ad would hide stand directly below it. They are asked for only when the large map is opened, not counted as a search, and without them ad and station still show. An ad that names only the town is not on it: the map shows the rooms around its station, and says so; that an ad of this kind is among the results there is never said.
- Map pictures come through our own small queue (`MapPictureClient`): four at a time, none for a place the map has already left, none beyond the edge of the screen, and none before the map stands at its place. The package's own way opened a connection for each of up to 70 pictures at once: on the emulator nothing appeared within 9 seconds and the app stood still for 2 seconds at a time; now 8 to 11 seconds for the first map, 4 to 5 for the next, 1 from the phone's storage (profile build, emulator without a graphics card, 2027-01-02; not measured on a phone).
- Icons are grouped by our own few lines instead of a further package from an unknown publisher.

**Alternatives:** Google Maps in the app (familiar, and free of charge in apps by its price list, but needs a billing account, keys and Google's libraries); the public OpenStreetMap servers (their rules do not suit a commercial app); sending the map pictures through our own server (hides the phones' addresses from OneMap, but costs traffic on a small server).

**Consequences:** OneMap sees the internet address of a phone and which part of the map it shows, never who it is or which ad (privacy notice). Its terms allow any use free of charge today, but do not name phone apps and can change: ask in writing before launch (K-227). When the pictures do not come, icons still stand in the right place on grey.
