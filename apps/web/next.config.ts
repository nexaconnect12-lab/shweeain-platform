import type { NextConfig } from 'next';

// Security headers that do not depend on the request. The Content-Security-Policy (with a per-request nonce),
// X-Robots-Tag and HSTS are set by src/proxy.ts, because they depend on runtime configuration.
const securityHeaders = [
  { key: 'X-Content-Type-Options', value: 'nosniff' },
  { key: 'Referrer-Policy', value: 'strict-origin-when-cross-origin' },
  { key: 'X-Frame-Options', value: 'DENY' },
  { key: 'Cross-Origin-Opener-Policy', value: 'same-origin' },
  { key: 'Permissions-Policy', value: 'camera=(), microphone=(), geolocation=(), payment=(), usb=()' },
];

const nextConfig: NextConfig = {
  poweredByHeader: false,
  reactStrictMode: true,
  // `/_next/image` answers 404 (T-115): it would resize photos for anybody and keep copies after an ad is removed.
  images: { unoptimized: true },
  experimental: { globalNotFound: true },
  async headers() {
    return [{ source: '/:path*', headers: securityHeaders }];
  },
  async rewrites() {
    // App-link association files (served only when configured, see src/lib/app-links.ts).
    return [
      { source: '/.well-known/assetlinks.json', destination: '/app-links/android' },
      { source: '/.well-known/apple-app-site-association', destination: '/app-links/apple' },
    ];
  },
};

export default nextConfig;
