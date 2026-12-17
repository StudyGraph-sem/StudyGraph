import { beforeEach, expect, it, vi } from 'vitest'
import { rememberShareToken } from '@/features/graph/share'
import { useGraphApi } from '@/api/graph'
import { useSubjectsApi } from '@/api/subjects'

const request = vi.hoisted(() => vi.fn<(path: string, options?: RequestInit) => Promise<unknown>>())
vi.mock('@/stores/auth', () => ({ useAuthStore: () => ({ authorizedRequest: request }) }))

beforeEach(() => { sessionStorage.clear(); request.mockReset(); request.mockResolvedValue({}) })

it('передаёт ключ предмета при открытии его роадмапа и графа', async () => {
  const subject = '22222222-2222-4222-8222-222222222222'
  const token = '33333333-3333-4333-8333-333333333333'
  rememberShareToken(subject, `#shareToken=${token}`)
  await useSubjectsApi().get(subject)
  await useSubjectsApi().roadmaps(subject)
  await useGraphApi().roadmap('roadmap', subject)
  await useGraphApi().graph('roadmap', subject)
  await useGraphApi().copy('roadmap', subject)
  for (const [, options] of request.mock.calls) {
    expect(new Headers(options?.headers).get('X-StudyGraph-Share-Token')).toBe(token)
  }
  request.mockClear()
  await useGraphApi().roadmap('other')
  expect(new Headers(request.mock.calls[0]![1]?.headers).has('X-StudyGraph-Share-Token')).toBe(false)
})
