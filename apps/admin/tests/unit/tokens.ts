// Test helpers: a locally generated RSA key, RS256 signing and a fake JWKS. Synthetic values only.
import { createSign, generateKeyPairSync, type KeyObject } from 'node:crypto';
import type { KeySource } from '@/lib/oidc/jwt';

export const ISSUER = 'http://127.0.0.1:5998/realms/shweeain';
export const CLIENT = 'shweeain-admin';
export const AUDIENCE = 'shweeain-api';
export const SUBJECT = '00000000-0000-4000-8000-0000000000a1';

export function keyPair(): { publicKey: KeyObject; privateKey: KeyObject } {
  return generateKeyPairSync('rsa', { modulusLength: 2048 });
}

const b64 = (value: unknown) => Buffer.from(JSON.stringify(value)).toString('base64url');

export function sign(payload: Record<string, unknown>, privateKey: KeyObject, header: Record<string, unknown> = { alg: 'RS256', kid: 'k1', typ: 'JWT' }): string {
  const input = `${b64(header)}.${b64(payload)}`;
  const signature = createSign('RSA-SHA256').update(input).sign(privateKey).toString('base64url');
  return `${input}.${signature}`;
}

export function keySource(keys: Record<string, KeyObject>): KeySource {
  return { getKey: async (kid) => keys[kid ?? ''] ?? null };
}

export function jwks(publicKey: KeyObject, kid = 'k1') {
  return { keys: [{ ...publicKey.export({ format: 'jwk' }), kid, use: 'sig', alg: 'RS256' }] };
}

export const nowSeconds = () => Math.floor(Date.now() / 1000);

export function accessClaims(overrides: Record<string, unknown> = {}): Record<string, unknown> {
  const now = nowSeconds();
  return { iss: ISSUER, sub: SUBJECT, aud: [AUDIENCE, 'account'], azp: CLIENT, typ: 'Bearer', acr: 'mfa', iat: now, exp: now + 300, ...overrides };
}

export function idClaims(nonce: string, overrides: Record<string, unknown> = {}): Record<string, unknown> {
  const now = nowSeconds();
  return { iss: ISSUER, sub: SUBJECT, aud: CLIENT, azp: CLIENT, typ: 'ID', acr: 'mfa', nonce, auth_time: now, iat: now, exp: now + 300, ...overrides };
}
