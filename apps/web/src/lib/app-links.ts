// Android App Links and iOS Universal Links association files (agreement §4 "app links"). Served only when the app's
// identity is configured. The Android app takes listing pages only (AndroidManifest.xml); iOS follows with its part (K-84).

type Env = Record<string, string | undefined>;

const FINGERPRINT = /^([0-9A-F]{2}:){31}[0-9A-F]{2}$/;
const PACKAGE = /^[a-zA-Z][a-zA-Z0-9_]*(\.[a-zA-Z][a-zA-Z0-9_]*)+$/;
const APPLE_APP_ID = /^[A-Z0-9]{10}\.[a-zA-Z0-9.-]+$/;

/** Paths the apps may open: listing and MRT pages in either language. */
export const APP_LINK_PATHS = ['/my/listings/*', '/en/listings/*', '/my/mrt/*', '/en/mrt/*'];

export function androidAssetLinks(env: Env = process.env): object[] | null {
  const pkg = env.SHWEEAIN_ANDROID_PACKAGE?.trim() ?? '';
  const prints = (env.SHWEEAIN_ANDROID_CERT_SHA256 ?? '')
    .split(',')
    .map((p) => p.trim().toUpperCase())
    .filter((p) => p !== '');
  if (!PACKAGE.test(pkg) || prints.length === 0 || !prints.every((p) => FINGERPRINT.test(p))) {
    return null;
  }

  return [
    {
      relation: ['delegate_permission/common.handle_all_urls'],
      target: { namespace: 'android_app', package_name: pkg, sha256_cert_fingerprints: prints },
    },
  ];
}

export function appleAppSiteAssociation(env: Env = process.env): object | null {
  const appId = env.SHWEEAIN_APPLE_APP_ID?.trim() ?? '';
  if (!APPLE_APP_ID.test(appId)) {
    return null;
  }

  return { applinks: { details: [{ appIDs: [appId], components: APP_LINK_PATHS.map((path) => ({ '/': path })) }] } };
}
