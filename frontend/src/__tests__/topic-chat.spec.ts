import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import TopicChat from '@/features/graph/TopicChat.vue'
import type { Topic } from '@/types/graph'

const chat = vi.hoisted(() => vi.fn())
vi.mock('@/api/graph', () => ({ useGraphApi: () => ({ chat }) }))
const topic: Topic = { id: 'one', roadmapId: 'roadmap', title: 'PostgreSQL', description: null, level: 1, importanceWeight: 1, positionX: null, positionY: null, studyStatus: 'not_started', isCompleted: false }

describe('учебный помощник', () => {
  beforeEach(() => vi.resetAllMocks())
  it('передаёт вопрос выбранной темы и показывает ответ', async () => {
    chat.mockResolvedValue({ content: 'Это база данных.' })
    const wrapper = mount(TopicChat, { props: { topic, subjectId: 'subject' } })
    await wrapper.get('textarea').setValue('Что это?')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(chat).toHaveBeenCalledWith('one', 'subject', [{ role: 'user', content: 'Что это?' }])
    expect(wrapper.text()).toContain('Это база данных.')
  })
  it('не показывает ответ от предыдущей темы после переключения', async () => {
    let resolve!: (value: { content: string }) => void
    chat.mockReturnValue(new Promise((done) => { resolve = done }))
    const wrapper = mount(TopicChat, { props: { topic, subjectId: 'subject' } })
    await wrapper.get('textarea').setValue('Вопрос')
    await wrapper.get('form').trigger('submit')
    await wrapper.setProps({ topic: { ...topic, id: 'two', title: 'SQL' } })
    resolve({ content: 'Старый ответ' })
    await flushPromises()
    expect(wrapper.text()).not.toContain('Старый ответ')
    expect(wrapper.text()).toContain('SQL')
  })
})
