import { useAuthStore } from '@/stores/auth'
import type { RoadmapSummary, Subject, SubjectInput } from '@/types/subjects'

export function useSubjectsApi() {
  const auth = useAuthStore()
  return {
    list: () => auth.authorizedRequest<Subject[]>('/subjects'),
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
      }),
  }
}
