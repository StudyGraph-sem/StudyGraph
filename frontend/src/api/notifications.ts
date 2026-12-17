import { useAuthStore } from '@/stores/auth'
import type {
  NotificationPageResponse,
  NotificationSettingsResponse,
  UnreadNotificationCountResponse,
  UpdateNotificationSettingsRequest,
} from './generated/types.gen'

export function useNotificationsApi() {
  const auth = useAuthStore()
  return {
    list: (page = 1) =>
      auth.authorizedRequest<NotificationPageResponse>(`/notifications?page=${page}&pageSize=20`),
    unreadCount: () =>
      auth.authorizedRequest<UnreadNotificationCountResponse>('/notifications/unread-count'),
    settings: () => auth.authorizedRequest<NotificationSettingsResponse>('/notifications/settings'),
    updateSettings: (input: UpdateNotificationSettingsRequest) =>
      auth.authorizedRequest<NotificationSettingsResponse>('/notifications/settings', {
        method: 'PUT',
        body: JSON.stringify(input),
      }),
    markRead: (id: string) =>
      auth.authorizedRequest<void>(`/notifications/${encodeURIComponent(id)}/read`, {
        method: 'PATCH',
      }),
  }
}
