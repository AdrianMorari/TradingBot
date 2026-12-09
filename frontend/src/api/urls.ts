// Empty means same-origin, including Vite and the container reverse proxy.
const backendOrigin = (import.meta.env.VITE_BACKEND_URL ?? '').trim().replace(/\/+$/, '')
export function backendUrl(path: string): string {
  return `${backendOrigin}${path}`
}
