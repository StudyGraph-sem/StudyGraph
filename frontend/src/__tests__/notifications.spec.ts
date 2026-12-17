import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import { authApi } from '@/api/auth'
import { useAuthStore } from '@/stores/auth'
import { useNotificationsStore } from '@/stores/notifications'
import NotificationBell from '@/components/NotificationBell.vue'
import NotificationSettings from '@/components/NotificationSettings.vue'
import NotificationsView from '@/views/NotificationsView.vue'
import type {
  NotificationPageResponse,
  NotificationSettingsResponse,
  UnreadNotificationCountResponse,
  UpdateNotificationSettingsRequest,
} from '@/api/generated/types.gen'

const api = vi.hoisted(() => ({
  list: vi.fn<(page: number) => Promise<NotificationPageResponse>>(),
  unreadCount: vi.fn<() => Promise<UnreadNotificationCountResponse>>(),
  settings: vi.fn<() => Promise<NotificationSettingsResponse>>(),
  updateSettings:
    vi.fn<(input: UpdateNotificationSettingsRequest) => Promise<NotificationSettingsResponse>>(),
  markRead: vi.fn<(id: string) => Promise<void>>(),
}))
vi.mock('@/api/notifications', () => ({ useNotificationsApi: () => api }))
const settings = { deadlineRemindersEnabled: true, reminderHoursBeforeDeadline: 24 }
const notification = {
  id: 'notice',
  taskId: 'task',
  taskTitle: 'Подготовить доклад',
  dueAt: '2026-12-10T12:00:00Z',
  createdAt: '2026-12-09T12:00:00Z',
  readAt: null,
}
const page: NotificationPageResponse = {
  items: [notification],
  totalCount: 1,
  unreadCount: 1,
  page: 1,
  pageSize: 20,
}
const wrappers: ReturnType<typeof mount>[] = []
beforeEach(async () => {
  vi.resetAllMocks()
  setActivePinia(createPinia())
  vi.spyOn(authApi, 'login').mockResolvedValue({
    accessToken: 'access',
    expiresAt: new Date(Date.now() + 900000).toISOString(),
    user: {
      id: 'owner',
      displayName: 'Анна',
      email: 'test@example.com',
      role: 'User',
      createdAt: '2026-12-09T12:00:00Z',
    },
  })
  vi.spyOn(authApi, 'logout').mockResolvedValue(undefined)
  await useAuthStore().login({ email: 'test@example.com', password: 'Test12345!' })
  api.settings.mockResolvedValue(settings)
  api.updateSettings.mockImplementation(async (input) => ({ ...settings, ...input }))
  api.list.mockResolvedValue(page)
  api.unreadCount.mockResolvedValue({ unreadCount: 1 })
  api.markRead.mockResolvedValue(undefined)
})
afterEach(() => {
  wrappers.splice(0).forEach((wrapper) => wrapper.unmount())
  vi.restoreAllMocks()
  vi.useRealTimers()
})
async function open(
  component: typeof NotificationsView | typeof NotificationSettings | typeof NotificationBell,
) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: ['/notifications', '/profile', '/tasks'].map((path) => ({
      path,
      component: { template: '<p />' },
    })),
  })
  await router.push('/notifications')
  const wrapper = mount(component, { global: { plugins: [router] } })
  wrappers.push(wrapper)
  await flushPromises()
  return wrapper
}
describe('Deadline notifications', () => {
  it('loads and saves personal settings, including an API failure and retry', async () => {
    const wrapper = await open(NotificationSettings)
    expect(wrapper.text()).toContain('24 часов')
    await wrapper.get('#deadline-reminders').setValue(false)
    api.updateSettings.mockRejectedValueOnce(new Error('Сервис временно недоступен.'))
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(wrapper.text()).toContain('Сервис временно недоступен.')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(api.updateSettings).toHaveBeenLastCalledWith({ deadlineRemindersEnabled: false })
    expect(wrapper.text()).toContain('Настройки сохранены.')
  })
  it('shows a real reminder and updates the list and unread counter after marking it read', async () => {
    const wrapper = await open(NotificationsView)
    expect(wrapper.text()).toContain('Подготовить доклад')
    api.list.mockResolvedValueOnce({
      ...page,
      unreadCount: 0,
      items: [{ ...notification, readAt: '2026-12-09T13:00:00Z' }],
    })
    api.unreadCount.mockResolvedValueOnce({ unreadCount: 0 })
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Отметить прочитанным')!
      .trigger('click')
    await flushPromises()
    expect(api.markRead).toHaveBeenCalledWith('notice')
    expect(wrapper.text()).toContain('Прочитано')
    expect(useNotificationsStore().unreadCount).toBe(0)
  })
  it('shows an empty state and allows retry after a list failure', async () => {
    api.list.mockRejectedValueOnce(new Error('Нет соединения.'))
    const wrapper = await open(NotificationsView)
    expect(wrapper.text()).toContain('Нет соединения.')
    api.list.mockResolvedValue({ ...page, items: [], totalCount: 0, unreadCount: 0 })
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Повторить')!
      .trigger('click')
    await flushPromises()
    expect(wrapper.text()).toContain('Напоминаний пока нет')
  })
  it('polls the header counter and stops polling after unmount', async () => {
    vi.useFakeTimers()
    const wrapper = await open(NotificationBell)
    expect(wrapper.text()).toContain('1')
    api.unreadCount.mockResolvedValue({ unreadCount: 2 })
    await vi.advanceTimersByTimeAsync(30000)
    expect(wrapper.text()).toContain('2')
    const calls = api.unreadCount.mock.calls.length
    wrapper.unmount()
    await vi.advanceTimersByTimeAsync(30000)
    expect(api.unreadCount).toHaveBeenCalledTimes(calls)
  })
  it('does not show a late unread count after logout', async () => {
    let finish: (value: UnreadNotificationCountResponse) => void = () => {}
    api.unreadCount.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          finish = resolve
        }),
    )
    const store = useNotificationsStore()
    const pending = store.refresh()
    await useAuthStore().logout()
    finish({ unreadCount: 12 })
    await pending
    expect(store.unreadCount).toBeNull()
  })
})
