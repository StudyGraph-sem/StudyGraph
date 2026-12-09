import { useAuthStore } from '@/stores/auth'
import type { ProgressHistoryPage, ProgressReport, Statistics } from '@/types/planning'

export function useLearningApi() {
  const auth = useAuthStore()
  const scopeQuery = (roadmapId?: string) =>
    roadmapId ? `?roadmapId=${encodeURIComponent(roadmapId)}` : ''
  return {
    statistics: (roadmapId?: string) =>
      auth.authorizedRequest<Statistics>(`/statistics${scopeQuery(roadmapId)}`),
    report: (roadmapId?: string) =>
      auth.authorizedRequest<ProgressReport>(`/reports/progress${scopeQuery(roadmapId)}`),
    pdf: (roadmapId?: string) =>
      auth.authorizedRequest<Blob>(`/reports/progress/pdf${scopeQuery(roadmapId)}`, {}, 'blob'),
    history: (page = 1) =>
      auth.authorizedRequest<ProgressHistoryPage>(`/progress/history?page=${page}&pageSize=20`),
  }
}
