import { useAuthStore } from '@/stores/auth'
import type { RoadmapSummary, Subject, SubjectInput } from '@/types/subjects'
import { shareHeaders } from '@/features/graph/share'

export function useSubjectsApi() {
  const auth = useAuthStore()
  return {
    list: () => auth.authorizedRequest<Subject[]>('/subjects'),
    get: (id: string) => auth.authorizedRequest<Subject>(`/subjects/${encodeURIComponent(id)}`, { headers: shareHeaders(id) }),
    shareLink: (id: string) => auth.authorizedRequest<{ shareUrl: string }>(`/subjects/${encodeURIComponent(id)}/share-link`),
    create: (input: SubjectInput) =>
      auth.authorizedRequest<Subject>('/subjects', { method: 'POST', body: JSON.stringify(input) }),
    update: (id: string, input: SubjectInput) =>
      auth.authorizedRequest<Subject>(`/subjects/${encodeURIComponent(id)}`, {
        method: 'PUT',
        body: JSON.stringify(input),
      }),
    remove: (id: string) =>
      auth.authorizedRequest<void>(`/subjects/${encodeURIComponent(id)}`, { method: 'DELETE' }),
    roadmaps: (id: string, signal?: AbortSignal) =>
      auth.authorizedRequest<RoadmapSummary[]>(`/subjects/${encodeURIComponent(id)}/roadmaps`, {
        signal,
        headers: shareHeaders(id),
      }),
  }
}
