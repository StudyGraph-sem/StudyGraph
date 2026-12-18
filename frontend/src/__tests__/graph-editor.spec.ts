import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { ApiError } from '@/api/http'
import { createPinia } from 'pinia'
import RoadmapGraphView from '@/views/RoadmapGraphView.vue'
import type { RoadmapGraph, Topic } from '@/types/graph'

const api = vi.hoisted(() => ({ roadmap: vi.fn<(...args: unknown[]) => Promise<unknown>>(), subject: vi.fn<(...args: unknown[]) => Promise<unknown>>(), graph: vi.fn<(...args: unknown[]) => Promise<unknown>>(), copy: vi.fn<(...args: unknown[]) => Promise<unknown>>(), createTopic: vi.fn<(...args: unknown[]) => Promise<unknown>>(), updateTopic: vi.fn<(...args: unknown[]) => Promise<unknown>>(), deleteTopic: vi.fn<(...args: unknown[]) => Promise<unknown>>(), updateStatus: vi.fn<(...args: unknown[]) => Promise<unknown>>(), createLink: vi.fn<(...args: unknown[]) => Promise<unknown>>(), deleteLink: vi.fn<(...args: unknown[]) => Promise<unknown>>() }))
const resetPosition = vi.hoisted(() => vi.fn<() => void>())
vi.mock('@/api/graph', () => ({ useGraphApi: () => api }))
vi.mock('vue-router', () => ({ useRoute: () => ({ params: { roadmapId: 'roadmap' } }) }))
vi.mock('@/features/graph/GraphCanvas.vue', () => ({
  default: { name: 'GraphCanvas', props: ['graph', 'canEdit', 'busy', 'selectedTopicId', 'selectedLinkKey'], emits: ['selectTopic', 'selectLink', 'moved'], setup(_: unknown, { expose }: { expose: (value: unknown) => void }) { expose({ resetPosition }) }, template: '<div class="graph-canvas-stub"></div>' },
}))

function makeTopic(id: string, title: string, overrides: Partial<Topic> = {}): Topic {
  return { id, title, roadmapId: 'roadmap', description: null, level: 1, importanceWeight: 1, positionX: null, positionY: null, studyStatus: 'not_started', isCompleted: false, ...overrides }
}
const parent = makeTopic('parent', 'Основы')
const child = makeTopic('child', 'HTTP', { level: 2, positionX: 12, positionY: 15, importanceWeight: 2 })
function example(): RoadmapGraph {
  return { roadmapId: 'roadmap', topics: [{ ...parent }, { ...child }], links: [{ roadmapId: 'roadmap', parentTopicId: 'parent', childTopicId: 'child' }], isCompleted: false }
}
function render() { return mount(RoadmapGraphView, { global: { plugins: [createPinia()], stubs: { RouterLink: { name: 'RouterLink', props: ['to'], template: '<a :href="to"><slot /></a>',} } } }) }
beforeEach(() => {
  vi.resetAllMocks()
  api.roadmap.mockResolvedValue({ id: 'roadmap', subjectId: 'subject', title: 'Backend', description: null })
  api.subject.mockResolvedValue({ id: 'subject', title: 'Информатика', description: null, visibility: 'private', canManage: true })
  api.graph.mockResolvedValue(example())
})

describe('Редактор графа', () => {
  it('создаёт тему в открытом роадмапе', async () => {
    api.graph.mockResolvedValueOnce({ roadmapId: 'roadmap', topics: [], links: [], isCompleted: false }).mockResolvedValue(example())
    api.createTopic.mockResolvedValue(child)
    const wrapper = render()
    await flushPromises()
    expect(wrapper.text()).toContain('Здесь появится граф')
    await wrapper.findAll('button').find((button) => button.text().includes('Добавить тему'))!.trigger('click')
    await wrapper.get('#topic-title').setValue(' HTTP ')
    await wrapper.get('#topic-level').setValue('2')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(api.createTopic).toHaveBeenCalledWith('roadmap', { title: 'HTTP', description: null, level: 2, importanceWeight: 1, positionX: null, positionY: null })
    expect(wrapper.findComponent({ name: 'GraphCanvas' }).props('selectedTopicId')).toBe('child')
  })

  it('объясняет недопустимую связь', async () => {
    api.createLink.mockRejectedValue(new ApiError(409, 'Conflict'))
    const wrapper = render()
    await flushPromises()
    await wrapper.findAll('button').find((button) => button.text() === 'Добавить связь')!.trigger('click')
    await wrapper.get('#link-parent').setValue('child')
    await wrapper.get('#link-child').setValue('parent')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(api.createLink).toHaveBeenCalledWith('roadmap', 'child', 'parent')
    expect(wrapper.get('[role="alert"]').text()).toContain('цикл')
  })

  it('сохраняет отсутствие уровня при редактировании темы', async () => {
    const topic = makeTopic('child', 'HTTP', { level: null })
    api.graph.mockResolvedValue({ ...example(), topics: [topic], links: [] })
    api.updateTopic.mockResolvedValue(topic)
    const wrapper = render()
    await flushPromises()
    await wrapper.get('#topic-picker').setValue('child')
    await wrapper.findAll('button').find((button) => button.text() === 'Изменить тему')!.trigger('click')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(api.updateTopic).toHaveBeenCalledWith('child', expect.objectContaining({ level: null }))
  })

  it('не показывает несохранённый статус', async () => {
    api.updateStatus.mockRejectedValue(new ApiError(0, 'offline'))
    const wrapper = render()
    await flushPromises()
    await wrapper.get('#topic-picker').setValue('child')
    await wrapper.get('#topic-status').setValue('completed')
    await flushPromises()
    expect((wrapper.get('#topic-status').element as HTMLSelectElement).value).toBe('not_started')
    expect(wrapper.get('[role="alert"]').text()).toContain('связаться с сервером')
  })

  it('не предлагает менять статус темы с подтемой и меняет статус листа', async () => {
    api.updateStatus.mockResolvedValue(child)
    const wrapper = render()
    await flushPromises()
    await wrapper.get('#topic-picker').setValue('parent')
    expect(wrapper.text()).toContain('Завершение рассчитывается по подтемам')
    expect(wrapper.find('#topic-status').exists()).toBe(false)
    await wrapper.get('#topic-picker').setValue('child')
    await wrapper.get('#topic-status').setValue('completed')
    await flushPromises()
    expect(api.updateStatus).toHaveBeenCalledWith('child', 'completed')
  })

  it('возвращает тему на прежнее место, если координаты не сохранились', async () => {
    api.updateTopic.mockRejectedValue(new ApiError(0, 'offline'))
    const wrapper = render()
    await flushPromises()
    wrapper.findComponent({ name: 'GraphCanvas' }).vm.$emit('moved', 'child', { x: 45.1234, y: 80 }, { x: 12, y: 15 })
    await flushPromises()
    expect(api.updateTopic).toHaveBeenCalledWith('child', { title: 'HTTP', description: null, level: 2, importanceWeight: 2, positionX: 45.123, positionY: 80 })
    expect(resetPosition).toHaveBeenCalledWith('child', { x: 12, y: 15 })
    expect(wrapper.get('[role="alert"]').text()).toContain('связаться с сервером')
  })

  it('показывает чужой граф без инструментов изменения', async () => {
    api.subject.mockResolvedValue({ id: 'subject', title: 'Информатика', visibility: 'public', canManage: false })
    const wrapper = render()
    await flushPromises()
    expect(wrapper.text()).not.toContain('Добавить тему')
    expect(wrapper.text()).not.toContain('Добавить связь')
    await wrapper.get('#topic-picker').setValue('child')
    expect(wrapper.text()).toContain('HTTP')
    expect(wrapper.find('#topic-status').exists()).toBe(false)
    expect(wrapper.findComponent({ name: 'GraphCanvas' }).props('canEdit')).toBe(false)
  })

  it('создаёт копию чужого роадмапа и предлагает её открыть', async () => {
    api.subject.mockResolvedValue({ id: 'subject', title: 'Информатика', visibility: 'unlisted', canManage: false })
    api.copy.mockResolvedValue({ subject: { id: 'own-subject' }, roadmap: { id: 'own-roadmap' } })
    const wrapper = render()
    await flushPromises()
    expect(wrapper.text()).toContain('прогресс начнётся заново')
    expect(wrapper.text()).toContain('заметки не копируются')
    await wrapper.findAll('button').find((button) => button.text() === 'Скопировать себе')!.trigger('click')
    await flushPromises()
    expect(api.copy).toHaveBeenCalledExactlyOnceWith('roadmap', 'subject')
    expect(wrapper.get('[role="status"]').text()).toContain('Копия создана')
    expect(wrapper.get('a[href="/roadmaps/own-roadmap"]').text()).toBe('Открыть копию')
    expect(wrapper.findAll('button').some((button) => button.text() === 'Скопировать себе')).toBe(false)
  })

  it('сообщает об ошибке копирования и позволяет повторить', async () => {
    api.subject.mockResolvedValue({ id: 'subject', title: 'Информатика', visibility: 'public', canManage: false })
    api.copy.mockRejectedValue(new ApiError(403, 'Forbidden'))
    const wrapper = render()
    await flushPromises()
    await wrapper.findAll('button').find((button) => button.text() === 'Скопировать себе')!.trigger('click')
    await flushPromises()
    expect(wrapper.get('[role="alert"]').text()).toContain('нет доступа')
    expect(wrapper.findAll('button').some((button) => button.text() === 'Скопировать себе')).toBe(true)
  })

  it('удаляет выбранную связь после подтверждения', async () => {
    api.deleteLink.mockResolvedValue(undefined)
    const wrapper = render()
    await flushPromises()
    wrapper.findComponent({ name: 'GraphCanvas' }).vm.$emit('selectLink', 'parent', 'child')
    await flushPromises()
    await wrapper.findAll('button').find((button) => button.text() === 'Удалить связь')!.trigger('click')
    await wrapper.findAll('button').find((button) => button.text() === 'Удалить')!.trigger('click')
    await flushPromises()
    expect(api.deleteLink).toHaveBeenCalledWith('roadmap', 'parent', 'child')
  })
})
