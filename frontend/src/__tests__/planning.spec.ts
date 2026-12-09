import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { flushPromises, mount } from '@vue/test-utils'
import { defineComponent } from 'vue'
import { useAuthStore } from '@/stores/auth'
import { request, ApiError } from '@/api/http'
import { useLearningApi } from '@/api/learning'
import { useTasksApi } from '@/api/tasks'
import { useAsyncData } from '@/composables/useAsyncData'
import ProgressSummary from '@/components/ProgressSummary.vue'
import StudyTaskForm from '@/components/StudyTaskForm.vue'
import TasksView from '@/views/TasksView.vue'
import type { LearningStatistics, StudyTask } from '@/types/planning'

const session = {
  accessToken: 'access',
  expiresAt: new Date(Date.now() + 900000).toISOString(),
  user: {
    id: 'user',
    email: 'test@example.com',
    displayName: 'Анна',
    role: 'User',
    createdAt: new Date().toISOString(),
  },
}
const task: StudyTask = {
  id: 'task',
  userId: 'user',
  title: 'Повторить темы',
  description: null,
  status: 'Todo',
  priority: 'High',
  dueAt: '2026-01-01T10:00:00Z',
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
  completedAt: null,
  isOverdue: true,
}
let fetchMock = vi.fn<typeof fetch>()
function reply(body: unknown, status = 200) {
  return new Response(status === 204 ? null : JSON.stringify(body), {
    status,
    headers: { 'Content-Type': 'application/json' },
  })
}
async function login() {
  fetchMock.mockResolvedValueOnce(reply(session))
  await useAuthStore().login({ email: session.user.email, password: 'Test12345!' })
}
beforeEach(() => {
  setActivePinia(createPinia())
  fetchMock = vi.fn<typeof fetch>()
  vi.stubGlobal('fetch', fetchMock)
})
afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('Typed planning clients', () => {
  it('sends filters to the server and encodes identifiers', async () => {
    await login()
    fetchMock.mockResolvedValue(reply({ items: [], totalCount: 0, page: 2, pageSize: 10 }))
    await useTasksApi().list({ page: 2, pageSize: 10, status: 'Completed', overdue: true })
    const url = new URL(String(fetchMock.mock.calls[1]![0]), 'https://localhost')
    expect(url.searchParams.get('status')).toBe('Completed')
    expect(url.searchParams.get('overdue')).toBe('true')
    expect(url.searchParams.get('page')).toBe('2')
    fetchMock.mockResolvedValueOnce(reply(null, 204))
    await useTasksApi().remove('unsafe/id')
    expect(fetchMock.mock.calls[2]![0]).toBe('/api/tasks/unsafe%2Fid')
  })
  it('downloads PDF through the same refresh and authorization pipeline', async () => {
    await login()
    fetchMock
      .mockResolvedValueOnce(reply({}, 401))
      .mockResolvedValueOnce(reply({ ...session, accessToken: 'renewed' }))
      .mockResolvedValueOnce(
        new Response('%PDF-test', { headers: { 'Content-Type': 'application/pdf' } }),
      )
    const blob = await useLearningApi().pdf()
    expect(blob.type).toBe('application/pdf')
    expect(new Headers(fetchMock.mock.calls[3]![1]!.headers).get('Authorization')).toBe(
      'Bearer renewed',
    )
  })
  it('does not refresh or clear a valid session on forbidden requests', async () => {
    await login()
    fetchMock.mockResolvedValueOnce(reply({}, 403))
    await expect(useTasksApi().list({ page: 1, pageSize: 10 })).rejects.toMatchObject({
      status: 403,
    })
    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(useAuthStore().authenticated).toBe(true)
  })
  it('shows field validation errors without exposing server exception text', async () => {
    fetchMock.mockResolvedValueOnce(reply({ errors: { title: ['Укажите название.'] } }, 400))
    await expect(request('/tasks')).rejects.toThrow('Укажите название.')
    fetchMock.mockResolvedValueOnce(reply({ detail: 'internal password information' }, 500))
    await expect(request('/tasks')).rejects.toThrow('Сервис временно недоступен.')
  })
  it('uses a general conflict message outside authentication', async () => {
    fetchMock.mockResolvedValueOnce(reply({}, 409))
    await expect(request('/tasks')).rejects.toThrow('Изменение конфликтует')
  })
})

describe('Progress and task forms', () => {
  it('distinguishes unavailable progress from actual zero', () => {
    const learning: LearningStatistics = {
      isAvailable: false,
      unavailableReason: 'Пока нет роадмапов',
      percentage: null,
      totalTopics: null,
      completedTopics: null,
      incompleteTopics: null,
      subjects: null,
      roadmaps: null,
    }
    const wrapper = mount(ProgressSummary, { props: { learning } })
    expect(wrapper.find('progress').exists()).toBe(false)
    expect(wrapper.text()).toContain('Пока нет роадмапов')
    wrapper.unmount()
    const zero = mount(ProgressSummary, {
      props: {
        learning: {
          ...learning,
          isAvailable: true,
          percentage: 0,
          totalTopics: 2,
          completedTopics: 0,
          incompleteTopics: 2,
          subjects: [],
          roadmaps: [],
        },
      },
    })
    expect(zero.get('[role="img"]').attributes('aria-label')).toBe('Взвешенный прогресс: 0%')
  })
  it('submits local deadlines as UTC and can clear nullable fields', async () => {
    const wrapper = mount(StudyTaskForm, { props: { task, busy: false } })
    await wrapper.get('#task-description').setValue('')
    await wrapper.get('#task-due').setValue('2026-06-15T12:30')
    await wrapper.get('form').trigger('submit')
    expect(wrapper.emitted('save')?.[0]?.[0]).toMatchObject({
      description: null,
      dueAt: new Date(2026, 5, 15, 12, 30).toISOString(),
    })
    await wrapper.get('#task-due').setValue('')
    await wrapper.get('form').trigger('submit')
    expect(wrapper.emitted('save')?.[1]?.[0]).toMatchObject({ dueAt: null })
  })
  it('renders server overdue state and completes a task through API', async () => {
    await login()
    fetchMock.mockResolvedValue(reply({ items: [task], totalCount: 1, page: 1, pageSize: 10 }))
    const wrapper = mount(TasksView)
    await flushPromises()
    expect(wrapper.text()).toContain('Просрочена')
    fetchMock
      .mockResolvedValueOnce(reply({ ...task, status: 'Completed', isOverdue: false }))
      .mockResolvedValueOnce(
        reply({
          items: [{ ...task, status: 'Completed', isOverdue: false }],
          totalCount: 1,
          page: 1,
          pageSize: 10,
        }),
      )
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Завершить')!
      .trigger('click')
    await flushPromises()
    const call = fetchMock.mock.calls.find((call) => call[1]?.method === 'PATCH')
    expect(JSON.parse(String(call![1]!.body))).toEqual({ status: 'Completed' })
    expect(wrapper.text()).toContain('Открыть снова')
    expect(wrapper.text()).not.toContain('Просрочена')
    wrapper.unmount()
  })
  it('does not delete until the user confirms', async () => {
    await login()
    fetchMock.mockResolvedValue(reply({ items: [task], totalCount: 1, page: 1, pageSize: 10 }))
    const wrapper = mount(TasksView)
    await flushPromises()
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Удалить')!
      .trigger('click')
    expect(wrapper.find('[role="alertdialog"]').exists()).toBe(true)
    expect(fetchMock.mock.calls.some((call) => call[1]?.method === 'DELETE')).toBe(false)
    fetchMock
      .mockResolvedValueOnce(reply(null, 204))
      .mockResolvedValueOnce(reply({ items: [], totalCount: 0, page: 1, pageSize: 10 }))
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Подтвердить удаление')!
      .trigger('click')
    await flushPromises()
    expect(fetchMock.mock.calls.some((call) => call[1]?.method === 'DELETE')).toBe(true)
    expect(wrapper.text()).toContain('Задач с такими условиями пока нет')
    wrapper.unmount()
  })
})

describe('Async loading', () => {
  it('handles retry and prevents older responses replacing newer data', async () => {
    let resolveOld: (value: string) => void = () => {}
    const loader = vi
      .fn<() => Promise<string>>()
      .mockImplementationOnce(
        () =>
          new Promise<string>((resolve) => {
            resolveOld = resolve
          }),
      )
      .mockResolvedValueOnce('new')
      .mockRejectedValueOnce(new ApiError(503, 'Недоступно'))
      .mockResolvedValueOnce('restored')
    let state: ReturnType<typeof useAsyncData<string>>
    const wrapper = mount(
      defineComponent({
        setup() {
          state = useAsyncData<string>(loader)
          return () => ''
        },
      }),
    )
    await state!.reload()
    resolveOld('old')
    await flushPromises()
    expect(state!.data.value).toBe('new')
    await state!.reload()
    expect(state!.error.value).toBe('Недоступно')
    await state!.reload()
    expect(state!.data.value).toBe('restored')
    expect(state!.error.value).toBe('')
    wrapper.unmount()
  })
})
