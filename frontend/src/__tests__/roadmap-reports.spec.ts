import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import ReportsView from '@/views/ReportsView.vue'
import ProgressSummary from '@/components/ProgressSummary.vue'
import { downloadPdf } from '@/features/planning/format'
import type { ProgressReport, Statistics } from '@/types/planning'

const api = vi.hoisted(() => ({
  statistics: vi.fn<() => Promise<Statistics>>(),
  report: vi.fn<(id?: string) => Promise<ProgressReport>>(),
  pdf: vi.fn<(id?: string) => Promise<Blob>>(),
}))
vi.mock('@/api/learning', () => ({ useLearningApi: () => api }))
vi.mock('@/features/planning/format', async (original) => ({
  ...(await original<typeof import('@/features/planning/format')>()),
  downloadPdf: vi.fn<(blob: Blob, roadmapId?: string) => void>(),
}))

const firstId = '11111111-1111-4111-8111-111111111111'
const secondId = '22222222-2222-4222-8222-222222222222'
const statistics: Statistics = {
  userId: 'owner',
  generatedAt: '2026-12-01T10:00:00Z',
  tasks: {
    totalTasks: 0,
    completedTasks: 0,
    incompleteTasks: 0,
    overdueTasks: 0,
    upcomingDeadlines: [],
  },
  learning: {
    isAvailable: true,
    unavailableReason: null,
    percentage: 50,
    totalTopics: 3,
    completedTopics: 2,
    incompleteTopics: 1,
    subjects: [
      { id: 'subject', title: 'Математика', totalTopics: 3, completedTopics: 2, percentage: 50 },
    ],
    roadmaps: [
      { id: firstId, title: 'Алгебра', totalTopics: 2, completedTopics: 1, percentage: 25 },
      { id: secondId, title: 'Геометрия', totalTopics: 1, completedTopics: 1, percentage: 100 },
    ],
  },
}
function report(id?: string): ProgressReport {
  const roadmap = statistics.learning.roadmaps!.find((item) => item.id === id)
  return {
    title: 'Отчёт о прогрессе',
    user: { id: 'owner', displayName: 'Анна' },
    scopeTitle: roadmap?.title ?? 'Все роадмапы',
    roadmapId: id ?? null,
    taskScopeDescription:
      'Все личные учебные задачи пользователя. Задачи пока не привязаны к роадмапам.',
    tasks: [],
    statistics: roadmap
      ? {
          ...statistics,
          learning: {
            ...statistics.learning,
            percentage: roadmap.percentage,
            totalTopics: roadmap.totalTopics,
            completedTopics: roadmap.completedTopics,
            incompleteTopics: roadmap.totalTopics - roadmap.completedTopics,
            roadmaps: [roadmap],
            subjects: [{ ...roadmap, id: 'subject', title: 'Математика' }],
          },
        }
      : statistics,
  }
}
const wrappers: ReturnType<typeof mount>[] = []
beforeEach(() => {
  vi.clearAllMocks()
  api.statistics.mockResolvedValue(statistics)
  api.report.mockImplementation(async (id) => report(id))
  api.pdf.mockResolvedValue(new Blob(['%PDF-test'], { type: 'application/pdf' }))
})
afterEach(() => {
  wrappers.splice(0).forEach((wrapper) => wrapper.unmount())
  vi.restoreAllMocks()
})
async function open(path = '/reports') {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/reports', component: ReportsView }],
  })
  await router.push(path)
  const wrapper = mount(ReportsView, { global: { plugins: [router] } })
  wrappers.push(wrapper)
  await flushPromises()
  return { wrapper, router }
}
function button(wrapper: ReturnType<typeof mount>, text: string) {
  return wrapper.findAll('button').find((item) => item.text() === text)!
}

describe('Roadmap reports', () => {
  it('uses the chosen roadmap for diagrams, PDF, print and the shareable URL', async () => {
    const { wrapper, router } = await open()
    expect(wrapper.get('[role="img"]').attributes('aria-label')).toContain('50%')
    await wrapper.get('#report-roadmap').setValue(firstId)
    await flushPromises()
    expect(router.currentRoute.value.query.roadmapId).toBe(firstId)
    expect(api.report).toHaveBeenLastCalledWith(firstId)
    expect(wrapper.get('[role="img"]').attributes('aria-label')).toContain('25%')
    expect(wrapper.text()).toContain('Задачи пока не привязаны к роадмапам')
    expect(wrapper.find('.report-document').text()).not.toContain('Геометрия')
    await button(wrapper, 'Скачать PDF').trigger('click')
    await flushPromises()
    expect(api.pdf).toHaveBeenLastCalledWith(firstId)
    expect(downloadPdf).toHaveBeenCalledWith(expect.any(Blob), firstId)
    const print = vi.spyOn(window, 'print').mockImplementation(() => {})
    await button(wrapper, 'Печать').trigger('click')
    expect(print).toHaveBeenCalledOnce()
    await wrapper.get('#report-roadmap').setValue('')
    await flushPromises()
    expect(api.report).toHaveBeenLastCalledWith(undefined)
    expect(wrapper.get('[role="img"]').attributes('aria-label')).toContain('50%')
  })

  it('opens a direct link and exposes roadmap report links from the progress chart', async () => {
    const { wrapper, router } = await open(`/reports?roadmapId=${secondId}`)
    expect(api.report).toHaveBeenCalledWith(secondId)
    expect(wrapper.get('[role="img"]').attributes('aria-label')).toContain('100%')
    const summary = mount(ProgressSummary, {
      props: { learning: statistics.learning },
      global: { plugins: [router] },
    })
    wrappers.push(summary)
    expect(summary.find(`a[href="/reports?roadmapId=${firstId}"]`).text()).toBe('Алгебра')
    expect(summary.findAll('progress').map((item) => item.attributes('value'))).toEqual([
      '50',
      '25',
      '100',
    ])
  })

  it('hides the previous report and disables export when the selected roadmap is unavailable', async () => {
    const { wrapper, router } = await open()
    api.report.mockRejectedValueOnce(new Error('Роадмап недоступен.'))
    await router.replace(`/reports?roadmapId=${crypto.randomUUID()}`)
    await flushPromises()
    expect(wrapper.find('.report-document').exists()).toBe(false)
    expect(wrapper.text()).toContain('Роадмап недоступен.')
    expect(button(wrapper, 'Скачать PDF').attributes('disabled')).toBeDefined()
    expect(button(wrapper, 'Печать').attributes('disabled')).toBeDefined()
    expect(api.pdf).not.toHaveBeenCalled()
  })

  it('does not replace the current report with a late response from the previous selection', async () => {
    let finishOld: (value: ProgressReport) => void = () => {}
    api.report.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          finishOld = resolve
        }),
    )
    const { wrapper, router } = await open()
    expect(button(wrapper, 'Скачать PDF').attributes('disabled')).toBeDefined()
    await router.replace(`/reports?roadmapId=${firstId}`)
    await flushPromises()
    finishOld(report())
    await flushPromises()
    expect(wrapper.get('[role="img"]').attributes('aria-label')).toContain('25%')
    expect(wrapper.find('.report-document').text()).not.toContain('Геометрия')
  })
})
