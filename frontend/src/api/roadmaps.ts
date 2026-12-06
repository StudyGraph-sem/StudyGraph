import { useAuthStore } from '@/stores/auth'
import type { RoadmapInput, RoadmapSummary } from '@/types/subjects'

export function useRoadmapsApi() {
  const auth = useAuthStore()
  return {
    create: (subjectId: string, input: RoadmapInput) =>
      auth.authorizedRequest<RoadmapSummary>(
        `/subjects/${encodeURIComponent(subjectId)}/roadmaps`,
        {
          method: 'POST',
          body: JSON.stringify(input),
        },
      ),
    update: (id: string, input: RoadmapInput) =>
      auth.authorizedRequest<RoadmapSummary>(`/roadmaps/${encodeURIComponent(id)}`, {
        method: 'PUT',
        body: JSON.stringify(input),
      }),
    remove: (id: string) =>
      auth.authorizedRequest<void>(`/roadmaps/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  }
}
