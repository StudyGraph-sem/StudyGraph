import { useAuthStore } from '@/stores/auth'
import type { Page, ProgressHistoryEvent, ProgressReport, Statistics } from '@/types/planning'

export function useLearningApi() {
  const auth = useAuthStore()
  return {
    statistics: () => auth.authorizedRequest<Statistics>('/statistics'),
    report: () => auth.authorizedRequest<ProgressReport>('/reports/progress'),
    pdf: () => auth.authorizedRequest<Blob>('/reports/progress/pdf', {}, 'blob'),
    history: (page = 1) =>
      auth.authorizedRequest<Page<ProgressHistoryEvent>>(
        `/progress/history?page=${page}&pageSize=20`,
      ),
  }
}
