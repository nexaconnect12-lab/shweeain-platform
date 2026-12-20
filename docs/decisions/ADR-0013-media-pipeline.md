# ADR-0013 Photo pipeline: uploads through the API, server-side re-encoding, S3-compatible storage, served by the API
Status: Accepted · 2026-12-20 (Phase 13; accepted with the owner's Phase 13 approval)

**Context:** Advertisers add photos to their ads (FR-LST-04: compression, EXIF stripping, reorder, cover). Phone photos carry GPS coordinates and camera details in EXIF metadata. That is personal data and could reveal the home's exact location, which the public listing hides on purpose (K-70, FR-LST-12). D-21 calls for object storage, but the production store is decided together with hosting (D-16). API_DESIGN §6 planned `POST /media/v1/uploads` with pre-signed URLs and a `complete` call. Photos may be public only while an active listing shows them: drafts, paused, rejected and removed listings must not leak them.

**Decision:**
- **A new Media module in Core.Api.** It has its own `media` schema, its own `MediaDbContext`, and domain, application and infrastructure projects. Listing and Media meet only through ports in their application layers, with adapters in Core.Api, as in ADR-0011:
  - Listing → Media: `IListingMediaDirectory` (which photos an advertiser owns, and their content hashes).
  - Media → Listing: `IMediaUsage` (is a photo public; which photos a listing or draft uses).
- **Uploads go through the API, not to pre-signed URLs.** `POST /media/v1/photos` takes the raw image body (`image/jpeg`, `image/png` or `image/webp`, at most `Media:MaxUploadBytes`, 15 MB by default). The read stops as soon as the limit is passed.
- **Every photo is re-encoded on the server with SkiaSharp.** The server:
  1. checks the format and the pixel count (`Media:MaxPixels`) before decoding;
  2. decodes at reduced scale where the format allows it (formats decoded at full size, such as PNG, are limited by `Media:MaxDecodedPixels`);
  3. shrinks to 1600 px, then applies the EXIF orientation;
  4. flattens transparency onto white;
  5. writes three JPEG variants with longest edges of 1600, 800 and 320 (`Media:JpegQuality`).

  At most `Media:MaxConcurrentProcessing` images are processed at once per instance. Further uploads wait `ProcessingWaitSeconds`, then get 503 `media.busy`.

  The original file is never stored. The variants carry no metadata at all.
- **The content hash of the original** (SHA-256) is kept for duplicate detection (FR-LST-11).
- **The app also compresses on the phone** before uploading (image_picker: at most 2048 px, quality 85), so uploads are small even on mobile data.
- **Storage** is reached through `IMediaStorage`, with an S3 adapter (AWSSDK.S3, path-style addressing allowed) configured under `Media:S3`. Access and secret keys come only from user secrets or the environment. Locally this is MinIO (the pinned image, opt-in `storage` Compose profile). With no storage configured, photo calls answer 503 and the rest of the API keeps working.
- **Photos are served by the API**, never from a public bucket: `GET /media/v1/photos/{id}/{thumb|medium|large}`.
  - Anyone may read a photo while an active, unexpired listing shows it. Those responses are `Cache-Control: public, max-age=Media:PublicCacheSeconds`.
  - Otherwise only the owner may read it, with `private, no-store` and `Vary: Authorization`. Everyone else gets 404.
  - Every photo response carries `nosniff` and `Content-Security-Policy: default-src 'none'; sandbox`.
- **Clean-up:** photos no listing or draft uses are deleted after `Media:UnusedRetentionHours`. Account deletion removes all of the user's photos, files included.

**Consequences:**
- No device location or camera data reaches storage or other users. Every stored file is a known-good JPEG, and image-parser exposure is limited to one library on the server.
- Bytes pass through Core.Api: about 15 MB at most per upload, in memory. Upload throughput is bound by API instances, not by the store. This is acceptable at MVP volume and is rate-limited (`ListingRateLimits:UploadsPerHour`).
- Serving through the API costs API bandwidth. A CDN in front of the public variants, honouring the cache headers, is the scaling path, and is decided with hosting (D-16).
- The store can be swapped (AWS S3, Cloudflare R2, a maintained MinIO fork) without code changes.
- Deviation from API_DESIGN §6: `/media/v1/uploads` with pre-signed URLs is replaced by `POST /media/v1/photos`. API_DESIGN has been updated.

**Alternatives rejected:**
- Pre-signed uploads straight to the bucket: the server would have to fetch and re-encode each file anyway to strip metadata and check it, adding a second round trip and a window in which an unchecked file sits in storage.
- A public bucket with unguessable keys: photos of drafts and removed listings would stay reachable by anyone holding the link.
- Stripping EXIF without re-encoding: it keeps whatever else the file contains (other metadata blocks, polyglot content).
