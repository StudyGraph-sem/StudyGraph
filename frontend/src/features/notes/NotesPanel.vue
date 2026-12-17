<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ApiError } from '@/api/http'
import { useNotesApi } from '@/api/notes'
import { useFilesApi } from '@/api/files'
import type { FileAsset, Note } from '@/types/notes'

const props = defineProps<{ topicId: string; subjectId: string; canEdit: boolean }>()
const notesApi = useNotesApi()
const filesApi = useFilesApi()
const notes = ref<Note[]>([])
const selectedNoteId = ref<string | null>(null)
const files = ref<FileAsset[]>([])
const loading = ref(false)
const saving = ref(false)
const error = ref('')
const notice = ref('')
const editorOpen = ref(false)
const noteForm = ref({ title: '', content: '' })
const editingNoteId = ref<string | null>(null)
const pendingFiles = ref<File[]>([])
const fileInput = ref<HTMLInputElement | null>(null)
const pendingFileInput = ref<HTMLInputElement | null>(null)
const selectedNote = computed(() => notes.value.find(note => note.id === selectedNoteId.value) ?? null)

function errorText(cause: unknown) {
  if (cause instanceof ApiError) {
    if (cause.status === 0) return 'Не удалось связаться с сервером. Проверь подключение.'
    if (cause.status === 401) return 'Сессия закончилась. Войди снова.'
    if (cause.status === 403) return 'У тебя нет прав на выполнение этого действия.'
    if (cause.status === 404) return 'Материал не найден. Обнови список.'
    if (cause.status === 400) return cause.message
  }
  return 'Не удалось выполнить действие. Попробуй ещё раз.'
}

async function loadNoteDetails() {
  const noteId = selectedNoteId.value
  const topicId = props.topicId
  const subjectId = props.subjectId

  if (!noteId) {
    files.value = []
    return
  }

  try {
    const loadedFiles = await filesApi.list(topicId, noteId, subjectId)

    if (
      props.topicId === topicId &&
      props.subjectId === subjectId &&
      selectedNoteId.value === noteId
    ) {
      files.value = loadedFiles
    }
  } catch (cause) {
    if (
      props.topicId === topicId &&
      props.subjectId === subjectId &&
      selectedNoteId.value === noteId
    ) {
      error.value = errorText(cause)
    }
  }
}

let loadRequestId = 0

async function load() {
  const requestId = ++loadRequestId
  const topicId = props.topicId
  const subjectId = props.subjectId

  files.value = []
  notes.value = []
  selectedNoteId.value = null
  editorOpen.value = false
  pendingFiles.value = []

  if (!topicId) {
    loading.value = false
    return
  }

  loading.value = true
  error.value = ''

  try {
    const loadedNotes = await notesApi.list(topicId, subjectId)

    if (
      requestId !== loadRequestId ||
      props.topicId !== topicId ||
      props.subjectId !== subjectId
    ) {
      return
    }

    notes.value = loadedNotes
    selectedNoteId.value = loadedNotes[0]?.id ?? null
  } catch (cause) {
    if (requestId === loadRequestId) {
      error.value = errorText(cause)
    }
  } finally {
    if (requestId === loadRequestId) {
      loading.value = false
    }
  }
}
watch(() => [props.topicId, props.subjectId], load, { immediate: true })
watch(selectedNoteId, () => { void loadNoteDetails() })

function createNote() { editingNoteId.value = null; noteForm.value = { title: '', content: '' }; pendingFiles.value = []; editorOpen.value = true; error.value = ''; notice.value = '' }
function editNote(note: Note) { editingNoteId.value = note.id; noteForm.value = { title: note.title, content: note.content }; pendingFiles.value = []; editorOpen.value = true; error.value = ''; notice.value = '' }
function selectPendingFiles(event: Event) {
  const input = event.target as HTMLInputElement
  const selected = Array.from(input.files ?? [])
  input.value = ''
  if (selected.some(file => file.size > 10 * 1024 * 1024)) {
    error.value = 'Размер файла не должен превышать 10 МБ.'
    return
  }
  pendingFiles.value = [...pendingFiles.value, ...selected]
  error.value = ''
}
function cancelNote() { pendingFiles.value = []; editorOpen.value = false; error.value = '' }
async function saveNote() {
  const title = noteForm.value.title.trim()
  if (!title) { error.value = 'Укажи название заметки.'; return }
  if (saving.value) return
  const topicId = props.topicId
  const queuedFiles = [...pendingFiles.value]
  saving.value = true; error.value = ''
  try {
    const input = { title, content: noteForm.value.content }
    const saved = editingNoteId.value ? await notesApi.update(topicId, editingNoteId.value, input) : await notesApi.create(topicId, input)
    if (props.topicId !== topicId) return
    notes.value = editingNoteId.value ? notes.value.map(note => note.id === saved.id ? saved : note) : [saved, ...notes.value]
    editingNoteId.value = saved.id
    const failed: File[] = []
    for (const file of queuedFiles) {
      try { await filesApi.upload(topicId, saved.id, file) }
      catch { failed.push(file) }
      if (props.topicId !== topicId) return
    }
    pendingFiles.value = failed
    selectedNoteId.value = saved.id
    if (failed.length) {
      error.value = 'Заметка сохранена, но некоторые файлы не загрузились. Попробуй сохранить ещё раз.'
      notice.value = ''
    } else {
      editorOpen.value = false
      notice.value = 'Заметка сохранена.'
      if (queuedFiles.length) await loadNoteDetails()
    }
  } catch (cause) { if (props.topicId === topicId) error.value = errorText(cause) }
  finally { saving.value = false }
}
async function deleteNote(note: Note) {
  if (!window.confirm(`Удалить заметку «${note.title}»?`)) return
  try {
    await notesApi.remove(props.topicId, note.id)
    notes.value = notes.value.filter(item => item.id !== note.id)
    if (selectedNoteId.value === note.id) selectedNoteId.value = notes.value[0]?.id ?? null
    notice.value = 'Заметка удалена.'
  } catch (cause) { error.value = errorText(cause) }
}

async function uploadFile(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]

  if (!props.canEdit || !file || !selectedNote.value) return

  if (file.size > 10 * 1024 * 1024) {
    error.value = 'Размер файла не должен превышать 10 МБ.'
    input.value = ''
    return
  }

  saving.value = true
  try {
    const result = await filesApi.upload(props.topicId, selectedNote.value.id, file)
    files.value = [...files.value, result]
    notice.value = 'Файл прикреплён.'
  } catch (cause) {
    error.value = errorText(cause)
  } finally {
    saving.value = false
    input.value = ''
  }
}

async function downloadFile(file: FileAsset) {
  if (!selectedNote.value) return

  try {
    const blob = await filesApi.download(
      props.topicId,
      selectedNote.value.id,
      file.id,
      props.subjectId,
    )

    const url = URL.createObjectURL(blob)
    const anchor = document.createElement('a')

    anchor.href = url
    anchor.download = file.fileName

    document.body.append(anchor)
    anchor.click()
    anchor.remove()

    window.setTimeout(() => {
      URL.revokeObjectURL(url)
    }, 1000)
  } catch (cause) {
    error.value = errorText(cause)
  }
}
async function deleteFile(file: FileAsset) {
  if (!selectedNote.value || !window.confirm(`Удалить файл «${file.fileName}»?`)) return
  try { await filesApi.remove(props.topicId, selectedNote.value.id, file.id); files.value = files.value.filter(item => item.id !== file.id) }
  catch (cause) { error.value = errorText(cause) }
}
function formatSize(bytes: number) { return bytes < 1024 ? `${bytes} Б` : bytes < 1048576 ? `${(bytes / 1024).toFixed(1)} КБ` : `${(bytes / 1048576).toFixed(1)} МБ` }
</script>

<template>
  <section class="notes-panel" aria-labelledby="notes-heading">
    <div class="notes-heading"><div><h3 id="notes-heading">Учебные материалы</h3><p>Заметки и файлы выбранной темы</p></div><button v-if="canEdit && !editorOpen" class="notes-button dark" type="button" @click="createNote">Добавить</button></div>
    <p v-if="error" class="notes-error" role="alert">{{ error }}</p><p v-if="notice" class="notes-notice" role="status">{{ notice }}</p><p v-if="loading" class="muted">Загружаем материалы…</p>
    <form v-if="editorOpen && canEdit" class="notes-form" @submit.prevent="saveNote"><h4>{{ editingNoteId ? 'Редактировать заметку' : 'Новая заметка' }}</h4><label for="note-title">Название</label><input id="note-title" v-model="noteForm.title" maxlength="200" required :disabled="saving" /><label for="note-content">Содержание</label><textarea id="note-content" v-model="noteForm.content" rows="5" required :disabled="saving" /><span class="attachment-label">Прикрепить файлы</span><div><button class="notes-button" type="button" :disabled="saving" @click="pendingFileInput?.click()">Выбрать файлы</button><input id="note-files" ref="pendingFileInput" class="pending-file-input" type="file" multiple :disabled="saving" tabindex="-1" aria-hidden="true" @change="selectPendingFiles" /></div><ul v-if="pendingFiles.length" class="plain-list"><li v-for="(file, index) in pendingFiles" :key="index"><span>{{ file.name }} <small>{{ formatSize(file.size) }}</small></span><button class="text-action" type="button" :disabled="saving" @click="pendingFiles.splice(index, 1)">Убрать</button></li></ul><div class="actions"><button class="notes-button dark" type="submit" :disabled="saving">{{ saving ? 'Сохраняем…' : 'Сохранить' }}</button><button class="notes-button" type="button" :disabled="saving" @click="cancelNote">Отмена</button></div></form>
    <p v-else-if="!loading && !notes.length" class="muted">В этой теме пока нет заметок.</p>
    <div v-if="notes.length" class="notes-layout"><div class="notes-list"><button v-for="note in notes" :key="note.id" type="button" class="note-option" :class="{ active: selectedNoteId === note.id }" :disabled="saving" @click="selectedNoteId = note.id; editorOpen = false"><strong>{{ note.title }}</strong><small>{{ new Date(note.updatedAt).toLocaleDateString('ru-RU') }}</small></button></div>
      <article v-if="selectedNote" class="note-detail"><div class="detail-heading"><h4>{{ selectedNote.title }}</h4><span v-if="canEdit" class="actions"><button class="text-action" type="button" :disabled="saving" @click="editNote(selectedNote)">Изменить</button><button class="text-action danger" type="button" :disabled="saving" @click="deleteNote(selectedNote)">Удалить</button></span></div><p class="note-content">{{ selectedNote.content }}</p>
        <div class="subsection"><div class="subheading"><h5>Прикреплённые файлы</h5><button v-if="canEdit" class="text-action" type="button" @click="fileInput?.click()">Добавить файл</button></div><input ref="fileInput" class="visually-hidden" type="file" :disabled="saving" @change="uploadFile" /><p v-if="!files.length" class="muted">Файлы не прикреплены.</p><ul v-else class="plain-list"><li v-for="file in files" :key="file.id"><span><strong>{{ file.fileName }}</strong><small>{{ formatSize(file.sizeBytes) }}</small></span><span class="actions"><button class="text-action" type="button" @click="downloadFile(file)">Скачать</button><button v-if="canEdit" class="text-action danger" type="button" @click="deleteFile(file)">Удалить</button></span></li></ul></div>
      </article>
    </div>
  </section>
</template>

<style scoped>
.attachment-label{font-size:12px;font-weight:600;color:#444}.notes-form .pending-file-input{position:absolute;width:1px;height:1px;padding:0;margin:-1px;overflow:hidden;clip:rect(0,0,0,0);white-space:nowrap;border:0}
.notes-panel{border-top:1px solid #ededeb;margin-top:22px;padding-top:20px;display:grid;gap:14px;min-width:0}.notes-heading,.detail-heading,.subheading{display:flex;align-items:center;justify-content:space-between;gap:10px}.notes-heading h3{font-size:16px;margin:0}.notes-heading p,.muted{font-size:12px;color:#777;line-height:1.5;margin:5px 0 0}.notes-button{min-height:34px;border:1px solid #d5d5d2;border-radius:999px;background:#fff;color:#252525;padding:0 12px;font-size:12px;font-weight:600}.notes-button.dark{background:#242424;color:#fff;border-color:#242424}.notes-form{display:grid;gap:8px}.notes-form h4{font-size:14px;margin:0 0 4px}.notes-form label{font-size:12px;font-weight:600;color:#444}.notes-form input,.notes-form textarea,.notes-form select{width:100%;min-width:0;border:1px solid #d5d5d2;border-radius:8px;padding:9px 10px;background:#fff;color:#222;font:inherit;font-size:13px}.notes-form textarea{resize:vertical}.actions{display:flex;align-items:center;gap:10px;flex-wrap:wrap}.notes-layout{display:grid;gap:12px}.notes-list{display:grid;gap:6px}.note-option{display:grid;gap:4px;text-align:left;border:1px solid #e7e7e5;border-radius:10px;background:#fff;padding:10px 12px;color:#333}.note-option.active{border-color:#777;background:#f7f7f6}.note-option strong{font-size:13px;overflow-wrap:anywhere}.note-option small,.plain-list small{font-size:11px;color:#888}.note-detail{border:1px solid #e7e7e5;border-radius:12px;padding:12px;min-width:0}.detail-heading h4{font-size:14px;margin:0;overflow-wrap:anywhere}.text-action{border:0;background:none;color:#555;padding:2px 0;font:inherit;font-size:12px;text-decoration:underline;text-underline-offset:2px}.danger{color:#98534e}.note-content{font-size:13px;line-height:1.6;color:#555;white-space:pre-wrap;overflow-wrap:anywhere}.subsection{border-top:1px solid #eee;margin-top:14px;padding-top:12px}.subsection h5{font-size:12px;margin:0 0 10px}.plain-list{list-style:none;padding:0;margin:8px 0 0;display:grid;gap:8px}.plain-list li{display:flex;align-items:center;justify-content:space-between;gap:8px;border-bottom:1px solid #f0f0ee;padding-bottom:7px}.plain-list li>span:first-child{display:grid;gap:3px;min-width:0;overflow-wrap:anywhere}.plain-list strong{font-size:12px}.notes-error,.notes-notice{font-size:12px;line-height:1.5;margin:0}.notes-error{color:#a33b37}.notes-notice{color:#55765d}.visually-hidden{position:absolute;width:1px;height:1px;padding:0;margin:-1px;overflow:hidden;clip:rect(0,0,0,0);white-space:nowrap;border:0}@media(min-width:1100px){.notes-layout{grid-template-columns:minmax(105px,.7fr) minmax(0,1.3fr);align-items:start}}
</style>
