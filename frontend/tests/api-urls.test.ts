import { afterEach, describe, expect, it, vi } from 'vitest'

afterEach(() => { vi.unstubAllEnvs(); vi.resetModules() })

describe('backend deployment URL', () => {
  it('uses same-origin routes when no external backend is configured', async () => {
    vi.stubEnv('VITE_BACKEND_URL', '')
    const { backendUrl } = await import('../src/api/urls.ts')
    expect(backendUrl('/api/settings')).toBe('/api/settings')
    expect(backendUrl('/hubs/market')).toBe('/hubs/market')
  })

  it('routes API and SignalR to the same external origin without duplicate slashes', async () => {
    vi.stubEnv('VITE_BACKEND_URL', ' https://api.example.com/ ')
    const { backendUrl } = await import('../src/api/urls.ts')
    expect(backendUrl('/api/settings')).toBe('https://api.example.com/api/settings')
    expect(backendUrl('/hubs/market')).toBe('https://api.example.com/hubs/market')
  })
})
