import type { TaskPriority, TaskStatus } from '@/types/planning'

export const statusLabels: Record<TaskStatus, string> = {
  Todo: 'Запланирована',
  InProgress: 'В работе',
  Completed: 'Завершена',
}
export const priorityLabels: Record<TaskPriority, string> = {
  Low: 'Низкий',
  Normal: 'Обычный',
  High: 'Высокий',
}
export function formatDate(value: string | null) {
  return value
    ? new Date(value).toLocaleString('ru-RU', { dateStyle: 'medium', timeStyle: 'short' })
    : 'Без срока'
}
export function localDateInput(value: string | null) {
  if (!value) return ''
  const date = new Date(value)
  return new Date(date.getTime() - date.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
}
export function downloadPdf(blob: Blob, roadmapId?: string) {
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  const prefix = roadmapId ? `studygraph-roadmap-${roadmapId}` : 'studygraph-report'
  link.download = `${prefix}-${new Date().toISOString().slice(0, 10)}.pdf`
  document.body.append(link)
  link.click()
  link.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}
