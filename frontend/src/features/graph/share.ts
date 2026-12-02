const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
const prefix = 'studygraph-share:'

export function rememberShareToken(subjectId: string, hash: string): void {
  if (!guid.test(subjectId) || !hash.startsWith('#')) return
  const token = new URLSearchParams(hash.slice(1)).get('shareToken')
  if (token && guid.test(token)) sessionStorage.setItem(prefix + subjectId.toLowerCase(), token)
}

export function shareToken(subjectId: string): string | null {
  if (!guid.test(subjectId)) return null
  const token = sessionStorage.getItem(prefix + subjectId.toLowerCase())
  return token && guid.test(token) ? token : null
}

export function shareHeaders(subjectId: string): HeadersInit {
  const token = shareToken(subjectId)
  return token ? { 'X-StudyGraph-Share-Token': token } : {}
}

export function clearShareTokens(): void {
  for (let index = sessionStorage.length - 1; index >= 0; index--) {
    const key = sessionStorage.key(index)
    if (key?.startsWith(prefix)) sessionStorage.removeItem(key)
  }
}
