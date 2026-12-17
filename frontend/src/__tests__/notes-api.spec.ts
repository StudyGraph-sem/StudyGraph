import { beforeEach, expect, it, vi } from 'vitest'
import { rememberShareToken } from '@/features/graph/share'
import { useNotesApi } from '@/api/notes'

const request = vi.hoisted(() =>
  vi.fn<(path: string, options?: RequestInit) => Promise<unknown>>(),
)

vi.mock('@/stores/auth', () => ({
  useAuthStore: () => ({ authorizedRequest: request }),
}))

beforeEach(() => {
  sessionStorage.clear()
  request.mockReset()
  request.mockResolvedValue([])
})

it('запрашивает заметки темы с share-токеном предмета', async () => {
  const subjectId = '22222222-2222-4222-8222-222222222222'
  const topicId = '11111111-1111-4111-8111-111111111111'
  const token = '33333333-3333-4333-8333-333333333333'

  rememberShareToken(subjectId, `#shareToken=${token}`)

  await useNotesApi().list(topicId, subjectId)

  expect(request).toHaveBeenCalledWith(
    `/topics/${topicId}/notes`,
    { headers: { 'X-StudyGraph-Share-Token': token } },
  )
})

it('создаёт заметку с JSON-телом', async () => {
  const topicId = '11111111-1111-4111-8111-111111111111'
  const input = { title: 'Конспект', content: 'Текст заметки' }

  await useNotesApi().create(topicId, input)

  expect(request).toHaveBeenCalledWith(`/topics/${topicId}/notes`, {
    method: 'POST',
    body: JSON.stringify(input),
  })
})

it('удаляет заметку методом DELETE', async () => {
  const topicId = '11111111-1111-4111-8111-111111111111'
  const noteId = '44444444-4444-4444-8444-444444444444'

  await useNotesApi().remove(topicId, noteId)

  expect(request).toHaveBeenCalledWith(
    `/topics/${topicId}/notes/${noteId}`,
    { method: 'DELETE' },
  )
})
