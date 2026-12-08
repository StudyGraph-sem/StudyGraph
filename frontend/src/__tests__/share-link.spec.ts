import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { rememberShareToken, shareHeaders, clearShareTokens } from '@/features/graph/share'
import SharedSubjectView from '@/views/SharedSubjectView.vue'
import { ApiError } from '@/api/http'

const subjectId = '22222222-2222-4222-8222-222222222222'
const token = '33333333-3333-4333-8333-333333333333'
const api = vi.hoisted(() => ({ get: vi.fn<(...args: unknown[]) => Promise<unknown>>(), roadmaps: vi.fn<(...args: unknown[]) => Promise<unknown>>() }))
vi.mock('@/api/subjects', () => ({ useSubjectsApi: () => api }))
vi.mock('vue-router', () => ({ useRoute: () => ({ params: { subjectId: '22222222-2222-4222-8222-222222222222' } }) }))

beforeEach(() => { sessionStorage.clear(); vi.resetAllMocks() })

describe('Ссылка на предмет', () => {
  it('сохраняет корректный ключ только для соответствующего предмета', () => {
    rememberShareToken(subjectId, `#shareToken=${token}`)
    expect(shareHeaders(subjectId)).toEqual({ 'X-StudyGraph-Share-Token': token })
    expect(shareHeaders('44444444-4444-4444-8444-444444444444')).toEqual({})
    rememberShareToken(subjectId, '#shareToken=invalid')
    expect(shareHeaders(subjectId)).toEqual({ 'X-StudyGraph-Share-Token': token })
    clearShareTokens()
    expect(shareHeaders(subjectId)).toEqual({})
  })

  it('показывает доступный предмет и ведёт к его графу', async () => {
    api.get.mockResolvedValue({ id: subjectId, title: 'Математика', description: null, canManage: false })
    api.roadmaps.mockResolvedValue([{ id: 'roadmap', subjectId, title: 'Алгебра', description: null }])
    const wrapper = mount(SharedSubjectView, { global: { stubs: { RouterLink: { name: 'RouterLink', props: ['to'], template: '<a><slot /></a>' } } } })
    await flushPromises()
    expect(wrapper.text()).toContain('Математика')
    expect(wrapper.text()).toContain('Алгебра')
    const link = wrapper.findAllComponents({ name: 'RouterLink' }).find((item) => item.text().includes('Открыть граф'))
    expect(link?.props('to')).toEqual({ path: '/roadmaps/roadmap', query: { subject: subjectId } })
    expect(wrapper.text()).not.toContain('Удалить')
  })

  it('сообщает об отсутствии доступа', async () => {
    api.get.mockRejectedValue(new ApiError(403, 'Forbidden'))
    api.roadmaps.mockResolvedValue([])
    const wrapper = mount(SharedSubjectView, { global: { stubs: { RouterLink: { template: '<a><slot /></a>' } } } })
    await flushPromises()
    expect(wrapper.get('[role="alert"]').text()).toContain('ссылка больше не даёт')
  })
})
