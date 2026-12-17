import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import NotesPanel from '@/features/notes/NotesPanel.vue'

const notes = vi.hoisted(() => ({ list: vi.fn(), create: vi.fn(), update: vi.fn(), remove: vi.fn() }))
const files = vi.hoisted(() => ({ list: vi.fn(), upload: vi.fn(), download: vi.fn(), remove: vi.fn() }))
vi.mock('@/api/notes', () => ({ useNotesApi: () => notes }))
vi.mock('@/api/files', () => ({ useFilesApi: () => files }))

const note = { id: 'note', topicId: 'topic', title: 'Конспект', content: 'Текст', createdAt: '2026-01-01', updatedAt: '2026-01-01' }
beforeEach(() => {
  vi.resetAllMocks()
  notes.list.mockResolvedValue([])
  notes.create.mockResolvedValue(note)
  notes.update.mockResolvedValue(note)
  files.list.mockResolvedValue([])
  files.upload.mockResolvedValue({ id: 'file', fileName: 'лекция.txt', sizeBytes: 3 })
})

async function prepare() {
  const wrapper = mount(NotesPanel, { props: { topicId: 'topic', subjectId: 'subject', canEdit: true } })
  await flushPromises()
  await wrapper.findAll('button').find(button => button.text() === 'Добавить')!.trigger('click')
  await wrapper.get('#note-title').setValue('Конспект')
  await wrapper.get('#note-content').setValue('Текст')
  return wrapper
}
async function choose(wrapper: Awaited<ReturnType<typeof prepare>>, chosen: File[]) {
  const input = wrapper.get('#note-files')
  Object.defineProperty(input.element, 'files', { configurable: true, value: chosen })
  await input.trigger('change')
}

describe('файлы при создании заметки', () => {
  it('сначала создаёт заметку, затем прикрепляет к ней выбранные файлы', async () => {
    const wrapper = await prepare()
    const file = new File(['abc'], 'лекция.txt', { type: 'text/plain' })
    await choose(wrapper, [file])
    expect(wrapper.text()).toContain('лекция.txt')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(notes.create).toHaveBeenCalledWith('topic', { title: 'Конспект', content: 'Текст' })
    expect(files.upload).toHaveBeenCalledWith('topic', 'note', file)
    expect(notes.create.mock.invocationCallOrder[0]).toBeLessThan(files.upload.mock.invocationCallOrder[0]!)
    expect(wrapper.text()).toContain('Заметка сохранена.')
  })

  it('повторно загружает только неудачные файлы и не создаёт вторую заметку', async () => {
    const wrapper = await prepare()
    const first = new File(['a'], 'первый.txt')
    const second = new File(['b'], 'второй.txt')
    files.upload.mockRejectedValueOnce(new Error('offline')).mockResolvedValue({ id: 'file' })
    await choose(wrapper, [first, second])
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(wrapper.get('[role="alert"]').text()).toContain('Заметка сохранена')
    expect(wrapper.text()).toContain('первый.txt')
    expect(wrapper.text()).not.toContain('второй.txt')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(notes.create).toHaveBeenCalledTimes(1)
    expect(notes.update).toHaveBeenCalledTimes(1)
    expect(files.upload).toHaveBeenCalledTimes(3)
    expect(files.upload).toHaveBeenLastCalledWith('topic', 'note', first)
    expect(wrapper.text()).toContain('Заметка сохранена.')
  })
})
