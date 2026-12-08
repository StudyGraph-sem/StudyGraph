import { afterEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import { useTasksApi } from '@/api/tasks'
import { useLearningApi } from '@/api/learning'
import { request } from '@/api/http'
import RegisterView from '@/views/RegisterView.vue'
import LoginView from '@/views/LoginView.vue'
import TasksView from '@/views/TasksView.vue'
import DashboardView from '@/views/DashboardView.vue'
import ReportsView from '@/views/ReportsView.vue'
import HistoryView from '@/views/HistoryView.vue'
import NotificationsView from '@/views/NotificationsView.vue'
import NotificationSettings from '@/components/NotificationSettings.vue'
import { useNotificationsApi } from '@/api/notifications'
import type { Topic } from '@/types/graph'
import type { RoadmapSummary, Subject } from '@/types/subjects'

const liveUrl = process.env.STUDYGRAPH_LIVE_URL
const realFetch = globalThis.fetch
const wrappers: ReturnType<typeof mount>[] = []
afterEach(() => {
  wrappers.splice(0).forEach((wrapper) => wrapper.unmount())
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

function useLiveFetch() {
  let cookie = ''
  vi.stubGlobal('fetch', async (input: string, init?: RequestInit) => {
    const headers = new Headers(init?.headers)
    headers.set('Origin', liveUrl!)
    if (cookie) headers.set('Cookie', cookie)
    const response = await realFetch(new URL(input, liveUrl), { ...init, headers })
    const setCookie = response.headers.get('set-cookie')
    if (setCookie) cookie = setCookie.split(';')[0]!
    return response
  })
}

describe.skipIf(!liveUrl)('Live frontend and backend integration', () => {
  it('registers, signs in, plans tasks, reads real progress, report, PDF and history, refreshes and logs out', async () => {
    setActivePinia(createPinia())
    useLiveFetch()
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [
        { path: '/register', component: RegisterView },
        { path: '/login', component: LoginView },
        { path: '/profile', component: { template: '<p>Профиль</p>' } },
        { path: '/reports', component: ReportsView },
      ],
    })
    await router.push('/register')
    const unique = crypto.randomUUID()
    const email = `planning-${unique}@example.com`
    const password = `StudyGraph!${unique}`
    const register = mount(RegisterView, { global: { plugins: [router] } })
    wrappers.push(register)
    await register.get('#register-name').setValue('Интеграционный тест')
    await register.get('#register-email').setValue(email)
    await register.get('#register-password').setValue(password)
    await register.get('#register-confirmation').setValue(password)
    await register.get('form').trigger('submit')
    await vi.waitFor(() => expect(router.currentRoute.value.path).toBe('/login'), {
      timeout: 10000,
    })
    register.unmount()
    const login = mount(LoginView, { global: { plugins: [router] } })
    wrappers.push(login)
    await login.get('#login-email').setValue(email)
    await login.get('#login-password').setValue(password)
    await login.get('form').trigger('submit')
    const auth = useAuthStore()
    await vi.waitFor(() => expect(auth.authenticated).toBe(true), { timeout: 10000 })
    await auth.loadProfile()
    expect(auth.user?.email).toBe(email)
    await auth.refresh()
    expect(auth.authenticated).toBe(true)
    login.unmount()

    const tasks = mount(TasksView)
    wrappers.push(tasks)
    await vi.waitFor(() => expect(tasks.text()).toContain('Задач с такими условиями пока нет'), {
      timeout: 10000,
    })
    await tasks
      .findAll('button')
      .find((button) => button.text() === 'Добавить задачу')!
      .trigger('click')
    await tasks.get('#task-title').setValue('Интеграционная задача')
    await tasks.get('#task-description').setValue('Проверка настоящего API')
    await tasks.get('#task-due').setValue('2020-01-01T10:00')
    await tasks.get('#task-priority').setValue('High')
    await tasks.get('form.card').trigger('submit')
    await vi.waitFor(() => expect(tasks.text()).toContain('Просрочена'), { timeout: 10000 })
    const tasksApi = useTasksApi()
    const created = (await tasksApi.list({ page: 1, pageSize: 10 })).items[0]!
    expect(created.isOverdue).toBe(true)
    await tasks
      .findAll('button')
      .find((button) => button.text() === 'Изменить')!
      .trigger('click')
    await tasks.get('#task-title').setValue('Задача после изменения')
    await tasks.get('form.card').trigger('submit')
    await vi.waitFor(
      () => expect(tasks.find('.task-item').text()).toContain('Задача после изменения'),
      { timeout: 10000 },
    )
    await tasks
      .findAll('button')
      .find((button) => button.text() === 'Завершить')!
      .trigger('click')
    await vi.waitFor(() => expect(tasks.text()).toContain('Открыть снова'), { timeout: 10000 })
    expect(
      (await tasksApi.list({ page: 1, pageSize: 10, status: 'Completed' })).items[0]!.completedAt,
    ).not.toBeNull()
    await tasks
      .findAll('button')
      .find((button) => button.text() === 'Открыть снова')!
      .trigger('click')
    await vi.waitFor(() => expect(tasks.text()).toContain('Просрочена'), { timeout: 10000 })

    const subject = await auth.authorizedRequest<Subject>('/subjects', {
      method: 'POST',
      body: JSON.stringify({ title: 'Проверка личного прогресса', visibility: 'private' }),
    })
    const roadmap = await auth.authorizedRequest<RoadmapSummary>(
      `/subjects/${subject.id}/roadmaps`,
      { method: 'POST', body: JSON.stringify({ title: 'Интеграционный роадмап' }) },
    )
    const topic = await auth.authorizedRequest<Topic>(`/roadmaps/${roadmap.id}/topics`, {
      method: 'POST',
      body: JSON.stringify({ title: 'Тема для завершения', importanceWeight: 1 }),
    })
    await auth.authorizedRequest(`/roadmaps/${roadmap.id}/topics`, {
      method: 'POST',
      body: JSON.stringify({ title: 'Тема следующего этапа', importanceWeight: 3 }),
    })
    await auth.authorizedRequest(`/topics/${topic.id}/status`, {
      method: 'PATCH',
      body: JSON.stringify({ studyStatus: 'completed' }),
    })
    const api = useLearningApi()
    const emptyRoadmap = await auth.authorizedRequest<RoadmapSummary>(
      `/subjects/${subject.id}/roadmaps`,
      {
        method: 'POST',
        body: JSON.stringify({ title: 'Пустой роадмап для проверки фильтра' }),
      },
    )
    const statistics = await api.statistics()
    expect(statistics.learning.percentage).toBe(25)
    expect(statistics.learning.completedTopics).toBe(1)
    const dashboard = mount(DashboardView, { global: { plugins: [router] } })
    wrappers.push(dashboard)
    await vi.waitFor(() => expect(dashboard.text()).toContain('25%'), { timeout: 10000 })
    await router.push(`/reports?roadmapId=${roadmap.id}`)
    const reports = mount(ReportsView, { global: { plugins: [router] } })
    wrappers.push(reports)
    await vi.waitFor(() => expect(reports.text()).toContain('Задача после изменения'), {
      timeout: 10000,
    })
    expect(reports.text()).toContain('25%')
    expect(reports.find('.report-document').text()).not.toContain(
      'Пустой роадмап для проверки фильтра',
    )
    const selected = await api.report(roadmap.id)
    expect(selected.roadmapId).toBe(roadmap.id)
    expect(selected.statistics.learning.roadmaps).toHaveLength(1)
    await reports.get('#report-roadmap').setValue(emptyRoadmap.id)
    await vi.waitFor(
      () => expect(reports.get('[role="img"]').attributes('aria-label')).toContain('0%'),
      { timeout: 10000 },
    )
    await reports.get('#report-roadmap').setValue(roadmap.id)
    await vi.waitFor(
      () => expect(reports.get('[role="img"]').attributes('aria-label')).toContain('25%'),
      { timeout: 10000 },
    )
    const blob = await api.pdf(roadmap.id)
    expect(blob.type).toBe('application/pdf')
    expect(await blob.slice(0, 5).text()).toBe('%PDF-')
    const downloaded: Blob[] = []
    vi.stubGlobal(
      'URL',
      class extends URL {
        static createObjectURL(value: Blob) {
          downloaded.push(value)
          return 'blob:studygraph-test'
        }
        static revokeObjectURL() {}
      },
    )
    const anchorClick = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    await reports
      .findAll('button')
      .find((button) => button.text() === 'Скачать PDF')!
      .trigger('click')
    await vi.waitFor(() => expect(anchorClick).toHaveBeenCalledOnce(), { timeout: 10000 })
    expect(await downloaded[0]!.slice(0, 5).text()).toBe('%PDF-')
    const print = vi.spyOn(window, 'print').mockImplementation(() => {})
    await reports
      .findAll('button')
      .find((button) => button.text() === 'Печать')!
      .trigger('click')
    expect(print).toHaveBeenCalledOnce()
    await vi.waitFor(
      async () =>
        expect((await api.history()).items.some((item) => item.topicId === topic.id)).toBe(true),
      { timeout: 20000, interval: 500 },
    )
    const history = mount(HistoryView, { global: { plugins: [router] } })
    wrappers.push(history)
    await vi.waitFor(() => expect(history.text()).toContain('Тема завершена'), { timeout: 10000 })
    await tasks
      .findAll('button')
      .find((button) => button.text() === 'Удалить')!
      .trigger('click')
    await tasks
      .findAll('button')
      .find((button) => button.text() === 'Подтвердить удаление')!
      .trigger('click')
    await vi.waitFor(() => expect(tasks.text()).toContain('Задач с такими условиями пока нет'), {
      timeout: 10000,
    })
    await auth.logout()
    expect(auth.authenticated).toBe(false)
    await expect(request('/auth/refresh', { method: 'POST' })).rejects.toMatchObject({
      status: 401,
    })
  }, 90000)

  it('receives a deadline reminder from the real background worker, reads it and saves notification settings', async () => {
    setActivePinia(createPinia())
    useLiveFetch()
    const unique = crypto.randomUUID()
    const email = `notifications-${unique}@example.com`
    const password = `StudyGraph!${unique}`
    await request('/auth/register', {
      method: 'POST',
      body: JSON.stringify({ email, password, displayName: 'Проверка уведомлений' }),
    })
    const auth = useAuthStore()
    await auth.login({ email, password })
    const tasks = useTasksApi()
    const task = await tasks.create({
      title: 'Проверить напоминание',
      description: null,
      priority: 'Normal',
      dueAt: new Date(Date.now() + 3600000).toISOString(),
    })
    try {
      const api = useNotificationsApi()
      await vi.waitFor(
        async () =>
          expect((await api.list()).items.some((item) => item.taskId === task.id)).toBe(true),
        { timeout: 75000, interval: 1000 },
      )
      const router = createRouter({
        history: createMemoryHistory(),
        routes: ['/notifications', '/profile', '/tasks'].map((path) => ({
          path,
          component: { template: '<p />' },
        })),
      })
      await router.push('/notifications')
      const notifications = mount(NotificationsView, { global: { plugins: [router] } })
      wrappers.push(notifications)
      await vi.waitFor(() => expect(notifications.text()).toContain('Проверить напоминание'), {
        timeout: 10000,
      })
      await notifications
        .findAll('button')
        .find((button) => button.text() === 'Отметить прочитанным')!
        .trigger('click')
      await vi.waitFor(() => expect(notifications.text()).toContain('Прочитано'), {
        timeout: 10000,
      })
      expect((await api.unreadCount()).unreadCount).toBe(0)
      const settings = mount(NotificationSettings, { global: { plugins: [router] } })
      wrappers.push(settings)
      await vi.waitFor(() => expect(settings.find('#deadline-reminders').exists()).toBe(true), {
        timeout: 10000,
      })
      await settings.get('#deadline-reminders').setValue(false)
      await settings.get('form').trigger('submit')
      await vi.waitFor(() => expect(settings.text()).toContain('Настройки сохранены.'), {
        timeout: 10000,
      })
      expect((await api.settings()).deadlineRemindersEnabled).toBe(false)
    } finally {
      await tasks.remove(task.id)
      await auth.logout()
    }
  }, 100000)
})
