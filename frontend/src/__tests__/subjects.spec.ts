import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { ApiError } from '@/api/http'
import SubjectsView from '@/views/SubjectsView.vue'

const api = vi.hoisted(() => ({
  list: vi.fn(),
  create: vi.fn(),
  update: vi.fn(),
  remove: vi.fn(),
  roadmaps: vi.fn(),
}))
vi.mock('@/api/subjects', () => ({ useSubjectsApi: () => api }))

const own = {
  id: 'one',
  title: 'Информатика',
  description: 'Программирование',
  visibility: 'private',
  canManage: true,
}
const publicSubject = {
  id: 'two',
  title: 'Математика',
  description: null,
  visibility: 'public',
  canManage: false,
}

beforeEach(() => {
  vi.resetAllMocks()
  api.list.mockResolvedValue([own, publicSubject])
  api.roadmaps.mockImplementation((id: string) =>
    Promise.resolve(id === 'one' ? [{ id: 'r1', title: 'Backend', subjectId: 'one' }] : []),
  )
})

describe('Предметы', () => {
  it('показывает роадмапы выбранного предмета и скрывает редактирование чужого', async () => {
    const wrapper = mount(SubjectsView)
    await flushPromises()
    expect(wrapper.text()).toContain('Информатика')
    expect(wrapper.text()).toContain('Backend')
    expect(wrapper.text()).toContain('Изменить предмет')
    expect(wrapper.text()).not.toContain('Программирование')
    expect(wrapper.text()).not.toContain('Роадмапы в этом предмете')
    expect(wrapper.text()).not.toContain('Внутри папки')
    await wrapper.get('button[aria-label="Выбрать предмет Математика"]').trigger('click')
    await flushPromises()
    expect(wrapper.get('.subject-name').text()).toBe('Математика')
    expect(wrapper.text()).toContain('Роадмапов пока нет')
    expect(wrapper.text()).not.toContain('Изменить предмет')
    expect(wrapper.text()).not.toContain('Удалить предмет')
    expect(wrapper.find('.folder-edit').exists()).toBe(false)
  })

  it('создаёт предмет и выбирает новую папку', async () => {
    api.create.mockResolvedValue({ ...own, id: 'new', title: 'Физика' })
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper
      .findAll('button')
      .find((button) => button.text().includes('Добавить предмет'))!
      .trigger('click')
    await wrapper.get('#subject-title').setValue(' Физика ')
    await wrapper.get('#subject-description').setValue(' Механика ')
    await wrapper.get('#subject-visibility').setValue('unlisted')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(api.create).toHaveBeenCalledWith({
      title: 'Физика',
      description: 'Механика',
      visibility: 'unlisted',
    })
    expect(wrapper.get('.subject-name').text()).toBe('Физика')
  })

  it('редактирует свой предмет', async () => {
    api.update.mockResolvedValue({ ...own, title: 'Разработка' })
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper.get('.folder-edit').trigger('click')
    await wrapper.get('#subject-title').setValue('Разработка')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(api.update).toHaveBeenCalledWith('one', {
      title: 'Разработка',
      description: 'Программирование',
      visibility: 'private',
    })
    expect(wrapper.get('.subject-name').text()).toBe('Разработка')
  })

  it('объясняет запрет удаления предмета с роадмапами', async () => {
    api.remove.mockRejectedValue(new ApiError(409, 'Conflict'))
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Удалить предмет')!
      .trigger('click')
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Удалить')!
      .trigger('click')
    await flushPromises()
    expect(wrapper.get('[role="alert"]').text()).toContain('Сначала удали роадмапы')
    expect(wrapper.get('.subject-name').text()).toBe('Информатика')
  })

  it('удаляет предмет после подтверждения и выбирает следующий', async () => {
    api.remove.mockResolvedValue(undefined)
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper.findAll('button').find((button) => button.text() === 'Удалить предмет')!.trigger('click')
    await wrapper.findAll('button').find((button) => button.text() === 'Удалить')!.trigger('click')
    await flushPromises()
    expect(api.remove).toHaveBeenCalledWith('one')
    expect(wrapper.get('.subject-name').text()).toBe('Математика')
    expect(wrapper.text()).not.toContain('Информатика')
  })

  it('предлагает создать первый предмет, когда список пуст', async () => {
    api.list.mockResolvedValue([])
    const wrapper = mount(SubjectsView)
    await flushPromises()
    expect(wrapper.text()).toContain('Здесь появятся твои предметы')
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Добавить предмет')!
      .trigger('click')
    expect(wrapper.get('form').text()).toContain('Новый предмет')
  })
})
