import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { ApiError } from '@/api/http'
import SubjectsView from '@/views/SubjectsView.vue'

const api = vi.hoisted(() => ({
  list: vi.fn<(...args: unknown[]) => Promise<unknown>>(),
  create: vi.fn<(...args: unknown[]) => Promise<unknown>>(),
  update: vi.fn<(...args: unknown[]) => Promise<unknown>>(),
  remove: vi.fn<(...args: unknown[]) => Promise<unknown>>(),
  roadmaps: vi.fn<(id: string) => Promise<unknown>>(),
  shareLink: vi.fn<(...args: unknown[]) => Promise<unknown>>(),
}))
const roadmapApi = vi.hoisted(() => ({ create: vi.fn<(...args: unknown[]) => Promise<unknown>>(), update: vi.fn<(...args: unknown[]) => Promise<unknown>>(), remove: vi.fn<(...args: unknown[]) => Promise<unknown>>() }))
vi.mock('@/api/subjects', () => ({ useSubjectsApi: () => api }))
vi.mock('@/api/roadmaps', () => ({ useRoadmapsApi: () => roadmapApi }))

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
  it('показывает владельцу ссылку на предмет с доступом по ссылке', async () => {
    api.list.mockResolvedValue([{ ...own, id: 'one', visibility: 'unlisted' }])
    api.shareLink.mockResolvedValue({ shareUrl: 'http://localhost:5173/subjects/one#shareToken=abc' })
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper.findAll('button').find((button) => button.text() === 'Получить ссылку')!.trigger('click')
    await flushPromises()
    expect(api.shareLink).toHaveBeenCalledWith('one')
    expect((wrapper.get('#share-url').element as HTMLInputElement).value).toContain('/subjects/one#shareToken=abc')
  })
  it('показывает переход к графу роадмапа', async () => {
    const wrapper = mount(SubjectsView, {
      global: { stubs: { RouterLink: { props: ['to'], template: '<a :href="to"><slot /></a>' } } },
    })
    await flushPromises()
    const link = wrapper.get('.roadmap-graph-link')
    expect(link.text()).toBe('Открыть граф')
    expect(link.attributes('href')).toBe('/roadmaps/r1')
  })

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
    expect(wrapper.find('.roadmap-add').exists()).toBe(false)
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
    await wrapper.get('.delete-confirm .button.dark').trigger('click')
    await flushPromises()
    expect(wrapper.get('[role="alert"]').text()).toContain('Сначала удали роадмапы')
    expect(wrapper.get('.subject-name').text()).toBe('Информатика')
  })

  it('удаляет предмет после подтверждения и выбирает следующий', async () => {
    api.remove.mockResolvedValue(undefined)
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper
      .findAll('button')
      .find((button) => button.text() === 'Удалить предмет')!
      .trigger('click')
    await wrapper.get('.delete-confirm .button.dark').trigger('click')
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

  it('создаёт роадмап в выбранном предмете', async () => {
    roadmapApi.create.mockResolvedValue({
      id: 'r2',
      subjectId: 'one',
      title: 'Веб',
      description: 'С нуля',
    })
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper.get('.roadmap-add').trigger('click')
    expect(wrapper.get('form').text()).toContain('Новый роадмап')
    await wrapper.get('#roadmap-title').setValue(' Веб ')
    await wrapper.get('#roadmap-description').setValue(' С нуля ')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(roadmapApi.create).toHaveBeenCalledWith('one', { title: 'Веб', description: 'С нуля' })
    expect(wrapper.findAll('.roadmap-list strong').map((item) => item.text())).toEqual([
      'Backend',
      'Веб',
    ])
  })

  it('показывает чужие роадмапы без действий изменения', async () => {
    api.roadmaps.mockResolvedValue([{ id: 'public-r', subjectId: 'two', title: 'Алгебра' }])
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper.get('button[aria-label="Выбрать предмет Математика"]').trigger('click')
    await flushPromises()
    expect(wrapper.get('.roadmap-list strong').text()).toBe('Алгебра')
    expect(wrapper.find('.roadmap-add').exists()).toBe(false)
    expect(wrapper.find('.roadmap-actions button').exists()).toBe(false)
    expect(wrapper.find('.roadmap-graph-link').exists()).toBe(true)
  })

  it('закрывает форму роадмапа при выборе другого предмета', async () => {
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper.get('.roadmap-add').trigger('click')
    expect(wrapper.get('form').text()).toContain('Новый роадмап')
    await wrapper.get('button[aria-label="Выбрать предмет Математика"]').trigger('click')
    await flushPromises()
    expect(wrapper.find('form').exists()).toBe(false)
    expect(wrapper.get('.subject-name').text()).toBe('Математика')
  })

  it('меняет название и описание существующего роадмапа', async () => {
    roadmapApi.update.mockResolvedValue({
      id: 'r1',
      subjectId: 'one',
      title: 'Сервер',
      description: 'Новое',
    })
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper.get('button[aria-label="Изменить роадмап Backend"]').trigger('click')
    await wrapper.get('#roadmap-title').setValue('Сервер')
    await wrapper.get('#roadmap-description').setValue('Новое')
    await wrapper.get('form').trigger('submit')
    await flushPromises()
    expect(roadmapApi.update).toHaveBeenCalledWith('r1', { title: 'Сервер', description: 'Новое' })
    expect(wrapper.get('.roadmap-list strong').text()).toBe('Сервер')
  })

  it('удаляет роадмап после подтверждения', async () => {
    roadmapApi.remove.mockResolvedValue(undefined)
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper.get('button[aria-label="Удалить роадмап Backend"]').trigger('click')
    expect(wrapper.text()).toContain('Удалить роадмап?')
    await wrapper.get('.roadmap-delete-confirm .button.dark').trigger('click')
    await flushPromises()
    expect(roadmapApi.remove).toHaveBeenCalledWith('r1')
    expect(wrapper.text()).toContain('Роадмапов пока нет')
  })

  it('не удаляет роадмап с темами и объясняет причину', async () => {
    roadmapApi.remove.mockRejectedValue(new ApiError(409, 'Conflict'))
    const wrapper = mount(SubjectsView)
    await flushPromises()
    await wrapper.get('button[aria-label="Удалить роадмап Backend"]').trigger('click')
    await wrapper.get('.roadmap-delete-confirm .button.dark').trigger('click')
    await flushPromises()
    expect(wrapper.get('[role="alert"]').text()).toContain('Сначала удали темы')
    expect(wrapper.get('.roadmap-list strong').text()).toBe('Backend')
  })
})
