import { useAuthStore } from '@/stores/auth'
import type { Page, StudyTask, StudyTaskInput, TaskFilters, TaskStatus } from '@/types/planning'

export function useTasksApi() {
  const auth = useAuthStore()
  return {
    list(filters: TaskFilters) {
      const query = new URLSearchParams()
      Object.entries(filters).forEach(([key, value]) => {
        if (value !== undefined) query.set(key, String(value))
      })
      return auth.authorizedRequest<Page<StudyTask>>(`/tasks?${query}`)
    },
    create: (input: StudyTaskInput) =>
      auth.authorizedRequest<StudyTask>('/tasks', { method: 'POST', body: JSON.stringify(input) }),
    update: (id: string, input: StudyTaskInput) =>
      auth.authorizedRequest<StudyTask>(`/tasks/${encodeURIComponent(id)}`, {
        method: 'PUT',
        body: JSON.stringify(input),
      }),
    status: (id: string, status: TaskStatus) =>
      auth.authorizedRequest<StudyTask>(`/tasks/${encodeURIComponent(id)}/status`, {
        method: 'PATCH',
        body: JSON.stringify({ status }),
      }),
    remove: (id: string) =>
      auth.authorizedRequest<void>(`/tasks/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  }
}
