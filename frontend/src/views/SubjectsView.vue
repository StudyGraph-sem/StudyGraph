<script setup lang="ts">
import { computed, onMounted, reactive, ref, watch } from 'vue'
import { ApiError } from '@/api/http'
import { useSubjectsApi } from '@/api/subjects'
import { useRoadmapsApi } from '@/api/roadmaps'
import type {
  RoadmapInput,
  RoadmapSummary,
  Subject,
  SubjectInput,
  SubjectVisibility,
} from '@/types/subjects'

const api = useSubjectsApi()
const roadmapApi = useRoadmapsApi()
const subjects = ref<Subject[]>([])
const selectedId = ref<string | null>(null)
const selected = computed(
  () => subjects.value.find((subject) => subject.id === selectedId.value) ?? null,
)
const selectedIndex = computed(() =>
  subjects.value.findIndex((subject) => subject.id === selectedId.value),
)
const backSubjects = computed(() => {
  if (selectedIndex.value < 0) return []
  return Array.from(
    { length: Math.min(3, subjects.value.length - 1) },
    (_, index) => subjects.value[(selectedIndex.value + index + 1) % subjects.value.length]!,
  )
})
const roadmaps = ref<RoadmapSummary[]>([])
const roadmapsLoading = ref(false)
const roadmapError = ref('')
const roadmapReloadKey = ref(0)
const loading = ref(true)
const saving = ref(false)
const error = ref('')
const actionError = ref('')
const sharedUrl = ref('')
const shareNotice = ref('')
const formMode = ref<'create' | 'edit' | null>(null)
const confirmDelete = ref(false)
const roadmapFormMode = ref<'create' | 'edit' | null>(null)
const roadmapEditingId = ref<string | null>(null)
const roadmapToDelete = ref<RoadmapSummary | null>(null)
const roadmapForm = reactive({ title: '', description: '' })
const form = reactive<{ title: string; description: string; visibility: SubjectVisibility }>({
  title: '',
  description: '',
  visibility: 'private',
})

function message(
  cause: unknown,
  action: 'list' | 'save' | 'delete' | 'roadmaps' | 'roadmap-save' | 'roadmap-delete',
) {
  if (cause instanceof ApiError) {
    if (cause.status === 0)
      return 'Не удалось связаться с сервером. Проверь подключение и попробуй снова.'
    if (cause.status === 401) return 'Сессия закончилась. Войди снова.'
    if (cause.status === 403) return 'У тебя нет доступа к этому действию.'
    if (cause.status === 404)
      return action.startsWith('roadmap')
        ? 'Роадмап или предмет не найден. Обнови список.'
        : 'Предмет не найден. Обнови список.'
    if (cause.status === 409 && action === 'delete')
      return 'Сначала удали роадмапы в этом предмете.'
    if (cause.status === 409 && action === 'roadmap-delete')
      return 'Сначала удали темы в этом роадмапе.'
    if (cause.status === 400)
      return action === 'roadmap-save'
        ? 'Проверь название роадмапа.'
        : 'Проверь название и остальные данные предмета.'
  }
  return action === 'roadmaps'
    ? 'Не удалось загрузить роадмапы. Попробуй снова.'
    : 'Не удалось выполнить действие. Попробуй снова.'
}

async function loadSubjects(preferredId?: string) {
  loading.value = true
  error.value = ''
  try {
    subjects.value = await api.list()
    selectedId.value = subjects.value.some((subject) => subject.id === preferredId)
      ? preferredId!
      : (subjects.value[0]?.id ?? null)
  } catch (cause) {
    error.value = message(cause, 'list')
  } finally {
    loading.value = false
  }
}

watch([selectedId, roadmapReloadKey], async ([id], _, onCleanup) => {
  roadmaps.value = []
  roadmapError.value = ''
  sharedUrl.value = ''
  shareNotice.value = ''
  actionError.value = ''
  confirmDelete.value = false
  formMode.value = null
  roadmapFormMode.value = null
  roadmapToDelete.value = null
  if (!id) {
    roadmapsLoading.value = false
    return
  }
  const controller = new AbortController()
  onCleanup(() => controller.abort())
  roadmapsLoading.value = true
  try {
    const result = await api.roadmaps(id, controller.signal)
    if (!controller.signal.aborted) roadmaps.value = result
  } catch (cause) {
    if (!controller.signal.aborted) roadmapError.value = message(cause, 'roadmaps')
  } finally {
    if (!controller.signal.aborted) roadmapsLoading.value = false
  }
})

function select(id: string) {
  if (!saving.value) selectedId.value = id
}
function move(step: number) {
  if (!subjects.value.length || saving.value) return
  selectedId.value =
    subjects.value[(selectedIndex.value + step + subjects.value.length) % subjects.value.length]!.id
}
function openCreate() {
  form.title = ''
  form.description = ''
  form.visibility = 'private'
  actionError.value = ''
  confirmDelete.value = false
  roadmapFormMode.value = null
  roadmapToDelete.value = null
  formMode.value = 'create'
}
function openEdit() {
  if (!selected.value?.canManage) return
  form.title = selected.value.title
  form.description = selected.value.description ?? ''
  form.visibility = selected.value.visibility
  actionError.value = ''
  confirmDelete.value = false
  roadmapFormMode.value = null
  roadmapToDelete.value = null
  formMode.value = 'edit'
}
function closeForm() {
  formMode.value = null
  actionError.value = ''
}
function setDeleteConfirmation(value: boolean) {
  confirmDelete.value = value
  actionError.value = ''
}
function openRoadmapForm(roadmap?: RoadmapSummary) {
  if (!selected.value?.canManage || saving.value || roadmapsLoading.value || roadmapError.value)
    return
  formMode.value = null
  confirmDelete.value = false
  roadmapToDelete.value = null
  actionError.value = ''
  roadmapEditingId.value = roadmap?.id ?? null
  roadmapForm.title = roadmap?.title ?? ''
  roadmapForm.description = roadmap?.description ?? ''
  roadmapFormMode.value = roadmap ? 'edit' : 'create'
}
function closeRoadmapForm() {
  roadmapFormMode.value = null
  actionError.value = ''
}
function askDeleteRoadmap(roadmap: RoadmapSummary) {
  if (!selected.value?.canManage || saving.value) return
  formMode.value = null
  roadmapFormMode.value = null
  confirmDelete.value = false
  roadmapToDelete.value = roadmap
  actionError.value = ''
}
function cancelRoadmapDelete() {
  roadmapToDelete.value = null
  actionError.value = ''
}
async function saveRoadmap() {
  if (!selected.value?.canManage || !roadmapFormMode.value) return
  const title = roadmapForm.title.trim()
  if (!title) {
    actionError.value = 'Введи название роадмапа.'
    return
  }
  const input: RoadmapInput = { title, description: roadmapForm.description.trim() || null }
  const subjectId = selected.value.id
  const editingId = roadmapFormMode.value === 'edit' ? roadmapEditingId.value : null
  saving.value = true
  actionError.value = ''
  try {
    const saved = editingId
      ? await roadmapApi.update(editingId, input)
      : await roadmapApi.create(subjectId, input)
    roadmaps.value = editingId
      ? roadmaps.value.map((item) => (item.id === saved.id ? saved : item))
      : [...roadmaps.value, saved]
    roadmapFormMode.value = null
  } catch (cause) {
    actionError.value = message(cause, 'roadmap-save')
  } finally {
    saving.value = false
  }
}
async function removeRoadmap() {
  if (!selected.value?.canManage || !roadmapToDelete.value) return
  const id = roadmapToDelete.value.id
  saving.value = true
  actionError.value = ''
  try {
    await roadmapApi.remove(id)
    roadmaps.value = roadmaps.value.filter((roadmap) => roadmap.id !== id)
    roadmapToDelete.value = null
  } catch (cause) {
    actionError.value = message(cause, 'roadmap-delete')
  } finally {
    saving.value = false
  }
}
async function save() {
  const title = form.title.trim()
  if (!title) {
    actionError.value = 'Введи название предмета.'
    return
  }
  const input: SubjectInput = {
    title,
    description: form.description.trim() || null,
    visibility: form.visibility,
  }
  const editingId = formMode.value === 'edit' ? selected.value?.id : null
  saving.value = true
  actionError.value = ''
  try {
    const saved = editingId ? await api.update(editingId, input) : await api.create(input)
    sharedUrl.value = ''
    shareNotice.value = ''
    if (editingId)
      subjects.value = subjects.value.map((subject) => (subject.id === saved.id ? saved : subject))
    else {
      subjects.value = [...subjects.value, saved]
      selectedId.value = saved.id
    }
    formMode.value = null
  } catch (cause) {
    actionError.value = message(cause, 'save')
  } finally {
    saving.value = false
  }
}
async function remove() {
  if (!selected.value?.canManage) return
  const id = selected.value.id
  saving.value = true
  actionError.value = ''
  try {
    await api.remove(id)
    subjects.value = subjects.value.filter((subject) => subject.id !== id)
    selectedId.value = subjects.value[0]?.id ?? null
    confirmDelete.value = false
  } catch (cause) {
    actionError.value = message(cause, 'delete')
  } finally {
    saving.value = false
  }
}
function visibilityLabel(visibility: SubjectVisibility) {
  return { private: 'Только для меня', public: 'Открытый', unlisted: 'По ссылке' }[visibility]
}
async function showShareLink() {
  const subject = selected.value
  if (!subject?.canManage || subject.visibility !== 'unlisted' || saving.value) return
  saving.value = true
  actionError.value = ''
  shareNotice.value = ''
  try {
    const response = await api.shareLink(subject.id)
    const url = new URL(response.shareUrl)
    if (url.pathname !== `/subjects/${subject.id}` || !url.hash.startsWith('#shareToken=')) throw new Error('Invalid link')
    if (selectedId.value === subject.id) sharedUrl.value = `${window.location.origin}${url.pathname}${url.hash}`
  } catch (cause) {
    actionError.value = cause instanceof ApiError && cause.status === 409
      ? 'Ссылка доступна для предмета с доступом по ссылке.'
      : 'Не удалось получить ссылку. Попробуй ещё раз.'
  } finally { saving.value = false }
}
async function copyShareLink() {
  try {
    await navigator.clipboard.writeText(sharedUrl.value)
    shareNotice.value = 'Ссылка скопирована.'
  } catch {
    shareNotice.value = 'Не удалось скопировать ссылку. Скопируй её из поля.'
  }
}
function countLabel(count: number, one: string, few: string, many: string) {
  const ending = count % 100
  return `${count} ${ending >= 11 && ending <= 14 ? many : count % 10 === 1 ? one : count % 10 >= 2 && count % 10 <= 4 ? few : many}`
}
onMounted(() => loadSubjects())
</script>

<template>
  <div class="subjects-page">
    <div class="page-heading">
      <div>
        <h1>Предметы</h1>
        <p>Твои и открытые предметы в одном месте.</p>
      </div>
      <button class="button dark" type="button" :disabled="saving" @click="openCreate">
        <span aria-hidden="true">＋</span> Добавить предмет
      </button>
    </div>

    <p v-if="loading" class="state" role="status">Загружаем предметы…</p>
    <div v-else-if="error" class="state" role="alert">
      <p>{{ error }}</p>
      <button class="button" type="button" @click="loadSubjects()">Попробовать снова</button>
    </div>
    <div v-else-if="!subjects.length && !formMode" class="empty-state">
      <div class="empty-icon" aria-hidden="true">＋</div>
      <h2>Здесь появятся твои предметы</h2>
      <p>Создай первый предмет, чтобы собрать в нём свои роадмапы.</p>
      <button class="button dark" type="button" @click="openCreate">Добавить предмет</button>
    </div>

    <div v-else class="workspace">
      <section v-if="selected" class="cabinet" aria-labelledby="cabinet-title">
        <div class="cabinet-head">
          <div>
            <h2 id="cabinet-title">Картотека</h2>
            <p>Выбери папку, чтобы посмотреть предмет</p>
          </div>
          <span class="counter">{{
            countLabel(subjects.length, 'предмет', 'предмета', 'предметов')
          }}</span>
        </div>
        <div class="cabinet-stage">
          <div class="back-files">
            <button
              v-for="(subject, index) in backSubjects"
              :key="subject.id"
              type="button"
              class="back-file"
              :class="`back-${index}`"
              :disabled="saving"
              :aria-label="`Выбрать предмет ${subject.title}`"
              @click="select(subject.id)"
            >
              <span>{{ subject.title }}</span>
            </button>
          </div>
          <article class="front-file" :class="{ 'front-fewer': backSubjects.length < 3 }">
            <div class="front-file-top">
              <h3>{{ selected.title }}</h3>
              <div v-if="selected.canManage" class="folder-actions">
                <button
                  class="roadmap-add"
                  type="button"
                  :disabled="saving || roadmapsLoading || !!roadmapError"
                  @click="openRoadmapForm()"
                >
                  ＋ Создать роадмап
                </button>
                <button class="folder-edit" type="button" :disabled="saving" @click="openEdit">
                  Редактировать
                </button>
              </div>
              <span v-else>Только просмотр</span>
            </div>
            <div class="front-file-body">
              <p v-if="roadmapsLoading" class="folder-message" role="status">Загружаем роадмапы…</p>
              <div v-else-if="roadmapError" role="alert">
                <p class="folder-message">{{ roadmapError }}</p>
                <button class="retry-link" type="button" @click="roadmapReloadKey++">
                  Попробовать снова
                </button>
              </div>
              <p v-else-if="!roadmaps.length" class="folder-message">Роадмапов пока нет.</p>
              <ul v-else class="roadmap-list">
                <li v-for="roadmap in roadmaps" :key="roadmap.id">
                  <span class="roadmap-icon" aria-hidden="true">⌘</span
                  ><RouterLink class="roadmap-info roadmap-open" :to="`/roadmaps/${roadmap.id}`"
                    ><strong>{{ roadmap.title }}</strong
                    ><small v-if="roadmap.description">{{ roadmap.description }}</small></RouterLink
                  >
                  <div class="roadmap-actions">
                    <RouterLink class="roadmap-graph-link" :to="`/roadmaps/${roadmap.id}`">Открыть граф</RouterLink>
                    <button
                      v-if="selected.canManage"
                      type="button"
                      :disabled="saving"
                      :aria-label="`Изменить роадмап ${roadmap.title}`"
                      @click="openRoadmapForm(roadmap)"
                    >
                      Изменить
                    </button>
                    <button
                      v-if="selected.canManage"
                      type="button"
                      :disabled="saving"
                      :aria-label="`Удалить роадмап ${roadmap.title}`"
                      @click="askDeleteRoadmap(roadmap)"
                    >
                      Удалить
                    </button>
                  </div>
                </li>
              </ul>
            </div>
          </article>
          <div class="cabinet-base" aria-hidden="true"></div>
        </div>
        <div v-if="subjects.length > 1" class="pagination">
          <button
            type="button"
            :disabled="saving"
            aria-label="Предыдущий предмет"
            @click="move(-1)"
          >
            ‹</button
          ><span>{{ selectedIndex + 1 }} из {{ subjects.length }}</span
          ><button type="button" :disabled="saving" aria-label="Следующий предмет" @click="move(1)">
            ›
          </button>
        </div>
      </section>

      <aside class="side-panel">
        <form v-if="roadmapFormMode" class="subject-form" @submit.prevent="saveRoadmap">
          <h2>{{ roadmapFormMode === 'create' ? 'Новый роадмап' : 'Изменить роадмап' }}</h2>
          <label for="roadmap-title">Название</label>
          <input
            id="roadmap-title"
            v-model="roadmapForm.title"
            maxlength="200"
            required
            :disabled="saving"
            autocomplete="off"
          />
          <label for="roadmap-description">Описание <span>необязательно</span></label>
          <textarea
            id="roadmap-description"
            v-model="roadmapForm.description"
            rows="4"
            :disabled="saving"
          ></textarea>
          <p v-if="actionError" class="action-error" role="alert">{{ actionError }}</p>
          <div class="form-actions">
            <button class="button dark" type="submit" :disabled="saving">
              {{ saving ? 'Сохраняем…' : 'Сохранить' }}
            </button>
            <button class="button" type="button" :disabled="saving" @click="closeRoadmapForm">
              Отмена
            </button>
          </div>
        </form>
        <div v-else-if="roadmapToDelete" class="roadmap-delete-confirm">
          <h2>Удалить роадмап?</h2>
          <p>Удалить «{{ roadmapToDelete.title }}»?</p>
          <p v-if="actionError" class="action-error" role="alert">{{ actionError }}</p>
          <div class="form-actions">
            <button class="button dark" type="button" :disabled="saving" @click="removeRoadmap">
              {{ saving ? 'Удаляем…' : 'Удалить' }}
            </button>
            <button class="button" type="button" :disabled="saving" @click="cancelRoadmapDelete">
              Отмена
            </button>
          </div>
        </div>
        <form v-else-if="formMode" class="subject-form" @submit.prevent="save">
          <h2>{{ formMode === 'create' ? 'Новый предмет' : 'Изменить предмет' }}</h2>
          <label for="subject-title">Название</label
          ><input
            id="subject-title"
            v-model="form.title"
            maxlength="200"
            required
            :disabled="saving"
            autocomplete="off"
          />
          <label for="subject-description">Описание <span>необязательно</span></label
          ><textarea
            id="subject-description"
            v-model="form.description"
            rows="4"
            :disabled="saving"
          ></textarea>
          <label for="subject-visibility">Кто может смотреть</label
          ><select id="subject-visibility" v-model="form.visibility" :disabled="saving">
            <option value="private">Только я</option>
            <option value="public">Все пользователи</option>
            <option value="unlisted">Только по ссылке</option>
          </select>
          <p v-if="actionError" class="action-error" role="alert">{{ actionError }}</p>
          <div class="form-actions">
            <button class="button dark" type="submit" :disabled="saving">
              {{ saving ? 'Сохраняем…' : 'Сохранить' }}</button
            ><button class="button" type="button" :disabled="saving" @click="closeForm">
              Отмена
            </button>
          </div>
        </form>
        <template v-else-if="selected"
          ><div class="side-header"><h2>О предмете</h2></div>
          <h3 class="subject-name">{{ selected.title }}</h3>
          <div class="divider"></div>
          <div class="metadata">
            <span>Доступ</span><strong>{{ visibilityLabel(selected.visibility) }}</strong>
          </div>
          <div v-if="selected.canManage" class="panel-actions">
            <button v-if="selected.visibility === 'unlisted'" class="button" type="button" :disabled="saving" @click="showShareLink">Получить ссылку</button>
            <div v-if="sharedUrl && selected.visibility === 'unlisted'" class="share-block"><label for="share-url">Ссылка на предмет</label><input id="share-url" :value="sharedUrl" readonly @focus="($event.target as HTMLInputElement).select()" /><button class="button" type="button" @click="copyShareLink">Скопировать</button><p v-if="shareNotice" role="status">{{ shareNotice }}</p></div>
            <button class="button" type="button" :disabled="saving" @click="openEdit">
              Изменить предмет</button
            ><button
              v-if="!confirmDelete"
              class="delete-link"
              type="button"
              :disabled="saving"
              @click="setDeleteConfirmation(true)"
            >
              Удалить предмет
            </button>
            <div v-else class="delete-confirm">
              <p>Удалить «{{ selected.title }}»?</p>
              <div>
                <button class="button dark" type="button" :disabled="saving" @click="remove">
                  {{ saving ? 'Удаляем…' : 'Удалить' }}</button
                ><button
                  class="button"
                  type="button"
                  :disabled="saving"
                  @click="setDeleteConfirmation(false)"
                >
                  Отмена
                </button>
              </div>
            </div>
          </div>
          <p v-if="actionError" class="action-error" role="alert">{{ actionError }}</p>
        </template>
      </aside>
    </div>
  </div>
</template>

<style>
body:has(.subjects-page) {
  margin: 0;
  background: #f7f7f6;
  color: #202020;
  font-family: 'Trebuchet MS', Arial, sans-serif;
}
body:has(.subjects-page) > #app > header {
  height: 74px;
  box-sizing: border-box;
  padding: 0 5%;
  display: flex;
  align-items: center;
  gap: 55px;
  background: #fff;
  border-bottom: 1px solid #e8e8e7;
}
body:has(.subjects-page) > #app > header > strong {
  font-size: 20px;
  letter-spacing: -0.8px;
}
body:has(.subjects-page) > #app > header nav {
  display: flex;
  gap: 30px;
  margin: 0;
}
body:has(.subjects-page) > #app > header nav a {
  text-decoration: none;
  color: #777;
  font-size: 14px;
}
body:has(.subjects-page) > #app > header nav a.router-link-active {
  color: #202020;
  font-weight: bold;
}
main:has(.subjects-page) {
  max-width: none;
}
@media (min-width: 1001px) and (min-height: 650px) {
  body:has(.subjects-page) {
    overflow: hidden;
  }
  main:has(.subjects-page) {
    height: calc(100vh - 74px);
    height: calc(100dvh - 74px);
    overflow: hidden;
  }
}
</style>
<style scoped>
.share-block{display:grid;gap:8px;font-size:13px}.share-block input{width:100%;min-width:0;box-sizing:border-box;border:1px solid #d5d5d2;border-radius:8px;padding:10px;font:inherit}.share-block p{margin:0;color:#666}
.subjects-page,
.subjects-page * {
  box-sizing: border-box;
}
.subjects-page {
  max-width: 1510px;
  margin: auto;
  padding: 43px 5% 80px;
}
.page-heading {
  display: flex;
  justify-content: space-between;
  align-items: end;
  gap: 18px;
  margin-bottom: 28px;
}
.page-heading h1 {
  font-size: clamp(30px, 3.3vw, 44px);
  line-height: 1.1;
  letter-spacing: -1.7px;
  margin: 0;
}
.page-heading p {
  color: #777;
  font-size: 15px;
  line-height: 1.5;
  margin: 10px 0 0;
}
.button {
  min-height: 44px;
  background: white;
  border: 1px solid #d5d5d2;
  border-radius: 999px;
  padding: 0 20px;
  font-size: 14px;
  font-weight: bold;
  color: #262626;
  margin: 0;
}
.button:hover {
  border-color: #6e6e6e;
}
.button.dark {
  background: #242424;
  color: #fff;
  border-color: #242424;
}
.button.dark:hover {
  background: #444;
}
.button:disabled,
.back-file:disabled {
  opacity: 0.6;
  cursor: wait;
}
.button span {
  font-size: 20px;
  font-weight: normal;
  vertical-align: -2px;
}
.state,
.empty-state {
  background: #eee;
  border-radius: 25px;
  padding: 30px;
}
.empty-state {
  text-align: center;
  padding: 65px 20px;
}
.empty-state h2 {
  font-size: 21px;
}
.empty-state p {
  color: #777;
  font-size: 14px;
}
.empty-icon {
  font-size: 28px;
  color: #777;
}
.workspace {
  display: grid;
  grid-template-columns: minmax(0, 1.65fr) minmax(290px, 0.78fr);
  gap: 20px;
  align-items: stretch;
}
.cabinet {
  background: #eeeeec;
  border-radius: 27px;
  padding: 27px 30px 18px;
  min-width: 0;
  overflow: hidden;
}
.cabinet-head {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 16px;
}
.cabinet-head h2 {
  margin: 0;
  font-size: 17px;
}
.cabinet-head p {
  font-size: 13px;
  color: #777;
  margin: 6px 0 0;
}
.counter {
  background: #fff;
  border-radius: 99px;
  color: #666;
  padding: 8px 11px;
  font-size: 12px;
  font-weight: bold;
  white-space: nowrap;
}
.cabinet-stage {
  max-width: 700px;
  height: 520px;
  margin: 30px auto 0;
  position: relative;
}
.back-files {
  position: absolute;
  inset: 0 5% auto;
  height: 220px;
}
.back-file {
  position: absolute;
  left: 0;
  width: 100%;
  height: 130px;
  border: 1px solid #444;
  border-radius: 13px 13px 5px 5px;
  text-align: left;
  padding: 13px 24px;
  color: #303030;
  font-size: 13px;
  font-weight: bold;
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  margin: 0;
  gap: 10px;
}
.back-file span:first-child {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.back-file:before {
  content: '';
  position: absolute;
  top: -11px;
  left: var(--tab-left, 25%);
  width: 27%;
  height: 13px;
  border: 1px solid #444;
  border-bottom: 0;
  border-radius: 10px 10px 0 0;
  background: inherit;
}
.back-file:hover {
  filter: brightness(1.05);
}
.back-0 {
  top: 12px;
  --tab-left: 18%;
  background: #c9c9c7;
  z-index: 1;
}
.back-1 {
  top: 58px;
  --tab-left: 53%;
  background: #d7d7d5;
  z-index: 2;
}
.back-2 {
  top: 104px;
  --tab-left: 28%;
  background: #e2e2e0;
  z-index: 3;
}
.front-file {
  position: absolute;
  z-index: 4;
  top: 151px;
  left: 5%;
  right: 5%;
  min-height: 310px;
  max-height: 350px;
  background: #fff;
  border: 1px solid #414141;
  border-radius: 14px 14px 8px 8px;
  box-shadow: 0 12px 25px #0000000c;
}
.front-file:before {
  content: '';
  position: absolute;
  top: -15px;
  left: 15%;
  width: 30%;
  height: 17px;
  border: 1px solid #414141;
  border-bottom: 0;
  border-radius: 10px 10px 0 0;
  background: #fff;
}
.front-file-top {
  position: relative;
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  padding: 20px 24px 17px;
  border-bottom: 1px solid #e6e6e4;
}
.front-file-top h3 {
  font-size: 15px;
  margin: 0;
  overflow-wrap: anywhere;
}
.front-file-top span {
  font-size: 12px;
  color: #777;
  white-space: nowrap;
}
.folder-actions {
  display: flex;
  align-items: center;
  gap: 14px;
  flex-wrap: wrap;
  justify-content: flex-end;
}
.roadmap-add {
  border: 0;
  background: none;
  padding: 4px 0;
  margin: 0;
  color: #242424;
  font-size: 12px;
  font-weight: bold;
  white-space: nowrap;
}
.roadmap-add:hover:not(:disabled),
.roadmap-actions button:hover:not(:disabled) {
  text-decoration: underline;
}
.roadmap-add:disabled,
.roadmap-actions button:disabled {
  opacity: 0.6;
  cursor: wait;
}
.folder-edit {
  border: 0;
  background: none;
  padding: 4px 0;
  margin: 0;
  color: #555;
  font-size: 12px;
  white-space: nowrap;
}
.folder-edit:hover {
  color: #111;
  text-decoration: underline;
}
.front-file-body {
  padding: 21px 24px 24px;
  max-height: 280px;
  overflow: auto;
}
.folder-caption,
.folder-message {
  font-size: 13px;
  color: #777;
  margin: 0 0 13px;
}
.retry-link {
  border: 0;
  background: none;
  padding: 0;
  margin: 0;
  font-size: 13px;
  text-decoration: underline;
}
.roadmap-list {
  padding: 0;
  margin: 0;
  list-style: none;
  display: grid;
  gap: 10px;
}
.roadmap-list li {
  background: #f3f3f1;
  border-radius: 15px;
  padding: 14px;
  display: flex;
  gap: 15px;
  align-items: center;
}
.roadmap-list strong {
  display: block;
  font-size: 14px;
  overflow-wrap: anywhere;
}
.roadmap-info {
  min-width: 0;
  flex: 1;
}
.roadmap-open {
  color: inherit;
  text-decoration: none;
}
.roadmap-open:hover strong {
  text-decoration: underline;
}
.roadmap-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
}
.roadmap-actions button {
  border: 0;
  background: none;
  padding: 4px 0;
  margin: 0;
  color: #555;
  font-size: 12px;
}
.roadmap-delete-confirm h2 {
  margin: 0;
  font-size: 17px;
}
.roadmap-delete-confirm p {
  font-size: 14px;
  overflow-wrap: anywhere;
}
.roadmap-list small {
  display: block;
  font-size: 12px;
  color: #777;
  margin-top: 5px;
  overflow-wrap: anywhere;
}
.roadmap-icon {
  width: 43px;
  height: 43px;
  display: grid;
  place-items: center;
  background: #dededc;
  border-radius: 11px;
  flex: none;
}
.cabinet-base {
  position: absolute;
  z-index: 5;
  bottom: 0;
  left: 0;
  right: 0;
  height: 35px;
  background: #d4d4d2;
  border: 1px solid #555;
  border-bottom: 0;
  border-radius: 5px 5px 0 0;
}
.cabinet-base:after {
  content: '';
  position: absolute;
  left: calc(50% - 35px);
  bottom: 0;
  width: 70px;
  height: 11px;
  border: 1px solid #888;
  border-bottom: 0;
  border-radius: 8px 8px 0 0;
}
.pagination {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 16px;
  margin-top: 14px;
  font-size: 13px;
  color: #666;
}
.pagination button {
  border: 1px solid #ccc;
  border-radius: 50%;
  background: #fff;
  width: 32px;
  height: 32px;
  padding: 0;
  margin: 0;
  font-size: 20px;
  line-height: 1;
}
.side-panel {
  background: white;
  border: 1px solid #e8e8e6;
  border-radius: 25px;
  padding: 26px;
  min-width: 0;
}
.side-header h2,
.subject-form h2 {
  font-size: 17px;
  margin: 0;
}
.subject-name {
  font-size: 26px;
  letter-spacing: -1px;
  margin: 29px 0 8px;
  overflow-wrap: anywhere;
}
.subject-description {
  font-size: 14px;
  color: #777;
  line-height: 1.6;
  margin: 0;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}
.divider {
  height: 1px;
  background: #ededeb;
  margin: 23px 0;
}
.metadata {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  font-size: 13px;
  color: #777;
}
.metadata strong {
  color: #343434;
  text-align: right;
}
.side-panel h4 {
  font-size: 14px;
  margin: 0 0 14px;
}
.panel-actions {
  display: grid;
  gap: 12px;
  margin-top: 30px;
}
.delete-link {
  border: 0;
  background: none;
  color: #735454;
  font-size: 13px;
  padding: 5px;
  margin: 0;
  text-align: center;
}
.delete-confirm p {
  font-size: 13px;
  overflow-wrap: anywhere;
}
.delete-confirm > div,
.form-actions {
  display: flex;
  gap: 8px;
  flex-wrap: wrap;
}
.action-error {
  font-size: 13px;
  line-height: 1.5;
  color: #a33b37;
}
.subject-form {
  display: grid;
  gap: 10px;
}
.subject-form h2 {
  margin-bottom: 10px;
}
.subject-form label {
  font-size: 13px;
  font-weight: bold;
  margin-top: 6px;
}
.subject-form label span {
  font-weight: normal;
  color: #888;
}
.subject-form input,
.subject-form textarea,
.subject-form select {
  width: 100%;
  font: inherit;
  font-size: 14px;
  color: #222;
  border: 1px solid #cfcfcd;
  border-radius: 8px;
  padding: 10px;
  background: white;
}
.subject-form textarea {
  resize: vertical;
}
.form-actions {
  margin-top: 12px;
}
@media (min-width: 1001px) and (min-height: 650px) {
  .subjects-page {
    height: 100%;
    display: flex;
    flex-direction: column;
    padding-top: 28px;
    padding-bottom: 24px;
  }
  .roadmap-graph-link {
    align-self: center;
    color: #242424;
    font-size: 12px;
    font-weight: bold;
    text-decoration: underline;
    white-space: nowrap;
  }
  .page-heading {
    flex-shrink: 0;
    margin-bottom: 20px;
  }
  .workspace {
    flex: 1;
    min-height: 0;
  }
  .cabinet {
    display: flex;
    flex-direction: column;
    min-height: 0;
  }
  .cabinet-stage {
    --file-step: clamp(32px, 4.5vh, 46px);
    width: 100%;
    height: auto;
    min-height: 0;
    flex: 1;
    margin-top: 20px;
  }
  .back-0 {
    top: 12px;
  }
  .back-1 {
    top: calc(12px + var(--file-step));
  }
  .back-2 {
    top: calc(12px + var(--file-step) + var(--file-step));
  }
  .front-file {
    top: calc(12px + var(--file-step) + var(--file-step) + var(--file-step));
    bottom: 45px;
    min-height: 0;
    max-height: none;
    display: flex;
    flex-direction: column;
  }
  .front-file-body {
    min-height: 0;
    flex: 1;
    padding: clamp(10px, 2vh, 21px) 24px;
  }
  .folder-message {
    margin-bottom: 0;
  }
  .pagination {
    flex-shrink: 0;
  }
  .side-panel {
    min-height: 0;
    overflow: auto;
  }
}
@media (min-width: 1001px) and (min-height: 650px) and (max-height: 760px) {
  .subjects-page {
    padding-top: 16px;
    padding-bottom: 12px;
  }
  .page-heading {
    margin-bottom: 12px;
  }
  .cabinet {
    padding-top: 18px;
    padding-bottom: 10px;
  }
  .cabinet-stage {
    --file-step: 28px;
    margin-top: 12px;
  }
  .front-file {
    bottom: 35px;
  }
  .front-file-top {
    padding-top: 12px;
    padding-bottom: 12px;
  }
  .side-panel {
    padding: 20px;
  }
  .subject-form {
    gap: 7px;
  }
}
@media (max-width: 1000px) {
  .workspace {
    grid-template-columns: 1fr;
  }
  .side-panel {
    min-height: 0;
  }
}
@media (max-width: 650px) {
  .subjects-page {
    padding: 28px 16px 50px;
  }
  .page-heading {
    align-items: flex-start;
    flex-direction: column;
  }
  .cabinet {
    padding: 23px 13px 18px;
  }
  .cabinet-head {
    padding: 0 5px;
  }
  .back-files {
    left: 2%;
    right: 2%;
  }
  .front-file {
    left: 2%;
    right: 2%;
  }
  .front-file-top {
    padding: 18px;
    align-items: flex-start;
    flex-direction: column;
  }
  .folder-actions {
    justify-content: flex-start;
  }
  .roadmap-list li {
    flex-wrap: wrap;
  }
  .roadmap-actions {
    width: 100%;
    padding-left: 58px;
  }
  .front-file-body {
    padding: 17px;
  }
  .side-panel {
    padding: 22px;
  }
  .counter {
    font-size: 11px;
  }
}
</style>
