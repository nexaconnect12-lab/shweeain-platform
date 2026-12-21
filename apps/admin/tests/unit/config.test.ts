import { describe, expect, it } from 'vitest';
import { ConfigError, readConfig } from '@/lib/config';

const env = {
  ADMIN_OIDC_ISSUER: 'http://localhost:58080/realms/shweeain',
  ADMIN_OIDC_CLIENT_SECRET: 'synthetic-secret',
  ADMIN_API_BASE_URL: 'http://localhost:5101/',
};

function problems(values: Record<string, string | undefined>): string[] {
  try {
    readConfig(values);
  } catch (error) {
    expect(error).toBeInstanceOf(ConfigError);
    return (error as ConfigError).problems;
  }

  throw new Error('expected a ConfigError');
}

describe('readConfig', () => {
  it('applies defaults for local development', () => {
    const c = readConfig(env);
    expect(c).toMatchObject({
      issuer: 'http://localhost:58080/realms/shweeain',
      clientId: 'shweeain-admin',
      publicUrl: 'http://localhost:3001',
      redirectUri: 'http://localhost:3001/auth/callback',
      postLogoutRedirectUri: 'http://localhost:3001/signed-out',
      apiBaseUrl: 'http://localhost:5101',
      idleMinutes: 30,
      maxHours: 8,
      secure: false,
      requiredAcr: 'mfa',
      apiAudience: 'shweeain-api',
    });
  });

  it('fails closed when required values are missing or placeholders', () => {
    expect(problems({})).toEqual(expect.arrayContaining([expect.stringMatching(/ADMIN_OIDC_ISSUER/), expect.stringMatching(/SECRET/), expect.stringMatching(/ADMIN_API_BASE_URL/)]));
    expect(problems({ ...env, ADMIN_OIDC_CLIENT_SECRET: 'CHANGE_ME' })).toEqual([expect.stringMatching(/SECRET/)]);
  });

  it('needs the public address in production', () => {
    expect(problems({ ...env, NODE_ENV: 'production' })).toEqual([expect.stringMatching(/ADMIN_PUBLIC_URL/)]);
  });

  it('requires https except for loopback addresses', () => {
    expect(problems({ ...env, ADMIN_OIDC_ISSUER: 'http://keycloak.example/realms/shweeain' })).toEqual([expect.stringMatching(/https/)]);
    expect(problems({ ...env, ADMIN_PUBLIC_URL: 'http://admin.example' })).toEqual([expect.stringMatching(/https/)]);
    expect(problems({ ...env, ADMIN_PUBLIC_URL: 'https://admin.example/sub' })).toEqual([expect.stringMatching(/origin/)]);
  });

  it('uses secure cookies on https and checks limits', () => {
    expect(readConfig({ ...env, ADMIN_PUBLIC_URL: 'https://admin.example' }).secure).toBe(true);
    expect(problems({ ...env, ADMIN_SESSION_IDLE_MINUTES: '0' })).toEqual([expect.stringMatching(/IDLE/)]);
    expect(problems({ ...env, ADMIN_SESSION_MAX_HOURS: 'eight' })).toEqual([expect.stringMatching(/MAX_HOURS/)]);
    expect(readConfig({ ...env, ADMIN_SESSION_IDLE_MINUTES: '15', ADMIN_SESSION_MAX_HOURS: '4' })).toMatchObject({ idleMinutes: 15, maxHours: 4 });
  });
});
