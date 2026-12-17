<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ApiError } from '@/api/http'
import { useNotesApi } from '@/api/notes'
import { useFilesApi } from '@/api/files'
import { useCustomFieldsApi } from '@/api/customFields'
import type { CustomFieldDefinition, CustomFieldType, CustomFieldValue, FileAsset, Note } from '@/types/notes'

const props = defineProps<{ topicId: string; subjectId: string; canEdit: boolean }>()
const notesApi = useNotesApi()
const filesApi = useFilesApi()
const fieldsApi = useCustomFieldsApi()
const notes = ref<Note[]>([])
const definitions = ref<CustomFieldDefinition[]>([])
const selectedNoteId = ref<string | null>(null)
const files = ref<FileAsset[]>([])
const values = ref<CustomFieldValue[]>([])
const savingField = ref(false)
const loading = ref(false)
const saving = ref(false)
const error = ref('')
const notice = ref('')
const editorOpen = ref(false)
const fieldsOpen = ref(false)
const noteForm = ref({ title: '', content: '' })
const editingNoteId = ref<string | null>(null)
const fieldForm = ref({ title: '', type: 'Text' as CustomFieldType })
const editingFieldId = ref<string | null>(null)
const fileInput = ref<HTMLInputElement | null>(null)
const selectedNote = computed(() => notes.value.find(note => note.id === selectedNoteId.value) ?? null)
const valueByField = computed(() => new Map(values.value.map(item => [item.customFieldDefinitionId, item])))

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
    values.value = []
    return
  }

  try {
    const [loadedFiles, loadedValues] = await Promise.all([
      filesApi.list(topicId, noteId, subjectId),
      fieldsApi.listValues(topicId, noteId, subjectId),
    ])

    if (
      props.topicId === topicId &&
      props.subjectId === subjectId &&
      selectedNoteId.value === noteId
    ) {
      files.value = loadedFiles
      values.value = loadedValues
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
  values.value = []
  notes.value = []
  definitions.value = []
  selectedNoteId.value = null
  editorOpen.value = false
  resetFieldForm()

  if (!topicId) {
    loading.value = false
    return
  }

  loading.value = true
  error.value = ''

  try {
    const [loadedNotes, loadedFields] = await Promise.all([
      notesApi.list(topicId, subjectId),
      fieldsApi.listDefinitions(topicId, subjectId),
    ])

    if (
      requestId !== loadRequestId ||
      props.topicId !== topicId ||
      props.subjectId !== subjectId
    ) {
      return
    }

    notes.value = loadedNotes
    definitions.value = loadedFields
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

function createNote() { editingNoteId.value = null; noteForm.value = { title: '', content: '' }; editorOpen.value = true; error.value = '' }
function editNote(note: Note) { editingNoteId.value = note.id; noteForm.value = { title: note.title, content: note.content }; editorOpen.value = true; error.value = '' }
async function saveNote() {
  const title = noteForm.value.title.trim()
  if (!title) { error.value = 'Укажи название заметки.'; return }
  saving.value = true; error.value = ''
  try {
    const input = { title, content: noteForm.value.content }
    const saved = editingNoteId.value ? await notesApi.update(props.topicId, editingNoteId.value, input) : await notesApi.create(props.topicId, input)
    notes.value = editingNoteId.value ? notes.value.map(note => note.id === saved.id ? saved : note) : [saved, ...notes.value]
    selectedNoteId.value = saved.id; editorOpen.value = false; notice.value = 'Заметка сохранена.'
  } catch (cause) { error.value = errorText(cause) }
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
function resetFieldForm() { editingFieldId.value = null; fieldForm.value = { title: '', type: 'Text' } }
function editField(field: CustomFieldDefinition) { editingFieldId.value = field.id; fieldForm.value = { title: field.title, type: field.type } }
async function saveField() {
  const title = fieldForm.value.title.trim()
  if (!title) {
    error.value = 'Укажи название поля.'
    return
  }
  if (savingField.value) return

  savingField.value = true

  try {
    const input = {
      title,
      type: fieldForm.value.type,
    }
    const saved = editingFieldId.value
      ? await fieldsApi.updateDefinition(props.topicId, editingFieldId.value, input)
      : await fieldsApi.createDefinition(props.topicId, input)
    definitions.value = editingFieldId.value
      ? definitions.value.map(field => field.id === saved.id ? saved : field)
      : [...definitions.value, saved]
    resetFieldForm()
    notice.value = 'Определение поля сохранено.'
  } catch (cause) {
    error.value = errorText(cause)
  } finally {
    savingField.value = false
  }
}
async function deleteField(field: CustomFieldDefinition) {
  if (!window.confirm(`Удалить поле «${field.title}»?`)) return
  try {
    await fieldsApi.removeDefinition(props.topicId, field.id)
    definitions.value = definitions.value.filter(item => item.id !== field.id)
    values.value = values.value.filter(item => item.customFieldDefinitionId !== field.id)
  } catch (cause) { error.value = errorText(cause) }
}
async function saveFieldValue(field: CustomFieldDefinition, raw: string) {
  const note = selectedNote.value
  if (!note) return
  try {
    const current = valueByField.value.get(field.id)
    if (raw === '') {
      if (current) { await fieldsApi.removeValue(props.topicId, note.id, field.id); values.value = values.value.filter(item => item.id !== current.id) }
      return
    }
    const saved = await fieldsApi.setValue(props.topicId, note.id, field.id, raw)
    values.value = [...values.value.filter(item => item.customFieldDefinitionId !== field.id), saved]
    notice.value = 'Значение поля сохранено.'
  } catch (cause) { error.value = errorText(cause) }
}
function formatSize(bytes: number) { return bytes < 1024 ? `${bytes} Б` : bytes < 1048576 ? `${(bytes / 1024).toFixed(1)} КБ` : `${(bytes / 1048576).toFixed(1)} МБ` }
</script>

<template>
  <section class="notes-panel" aria-labelledby="notes-heading">
    <div class="notes-heading"><div><h3 id="notes-heading">Учебные материалы</h3><p>Заметки и файлы выбранной темы</p></div><button v-if="canEdit && !editorOpen" class="notes-button dark" type="button" @click="createNote">Добавить</button></div>
    <p v-if="error" class="notes-error" role="alert">{{ error }}</p><p v-if="notice" class="notes-notice" role="status">{{ notice }}</p><p v-if="loading" class="muted">Загружаем материалы…</p>
    <form v-if="editorOpen && canEdit" class="notes-form" @submit.prevent="saveNote"><h4>{{ editingNoteId ? 'Редактировать заметку' : 'Новая заметка' }}</h4><label for="note-title">Название</label><input id="note-title" v-model="noteForm.title" maxlength="200" required :disabled="saving" /><label for="note-content">Содержание</label><textarea id="note-content" v-model="noteForm.content" rows="5" required :disabled="saving" /><div class="actions"><button class="notes-button dark" type="submit" :disabled="saving">{{ saving ? 'Сохраняем…' : 'Сохранить' }}</button><button class="notes-button" type="button" @click="editorOpen = false">Отмена</button></div></form>
    <p v-else-if="!loading && !notes.length" class="muted">В этой теме пока нет заметок.</p>
    <div v-if="notes.length" class="notes-layout"><div class="notes-list"><button v-for="note in notes" :key="note.id" type="button" class="note-option" :class="{ active: selectedNoteId === note.id }" @click="selectedNoteId = note.id; editorOpen = false"><strong>{{ note.title }}</strong><small>{{ new Date(note.updatedAt).toLocaleDateString('ru-RU') }}</small></button></div>
      <article v-if="selectedNote" class="note-detail"><div class="detail-heading"><h4>{{ selectedNote.title }}</h4><span v-if="canEdit" class="actions"><button class="text-action" type="button" @click="editNote(selectedNote)">Изменить</button><button class="text-action danger" type="button" @click="deleteNote(selectedNote)">Удалить</button></span></div><p class="note-content">{{ selectedNote.content }}</p>
        <div class="subsection"><div class="subheading"><h5>Прикреплённые файлы</h5><button v-if="canEdit" class="text-action" type="button" @click="fileInput?.click()">Добавить файл</button></div><input ref="fileInput" class="visually-hidden" type="file" :disabled="saving" @change="uploadFile" /><p v-if="!files.length" class="muted">Файлы не прикреплены.</p><ul v-else class="plain-list"><li v-for="file in files" :key="file.id"><span><strong>{{ file.fileName }}</strong><small>{{ formatSize(file.sizeBytes) }}</small></span><span class="actions"><button class="text-action" type="button" @click="downloadFile(file)">Скачать</button><button v-if="canEdit" class="text-action danger" type="button" @click="deleteFile(file)">Удалить</button></span></li></ul></div>
        <div v-if="definitions.length" class="subsection"><h5>Дополнительные поля</h5><div v-for="field in definitions" :key="field.id" class="custom-field"><label :for="`field-${field.id}`">{{ field.title }}</label><input v-if="field.type === 'Text'" :id="`field-${field.id}`" :value="valueByField.get(field.id)?.value ?? ''" :disabled="!canEdit" type="text" @change="saveFieldValue(field, ($event.target as HTMLInputElement).value)" /><input v-else-if="field.type === 'Number'" :id="`field-${field.id}`" :value="valueByField.get(field.id)?.value ?? ''" :disabled="!canEdit" type="number" @change="saveFieldValue(field, ($event.target as HTMLInputElement).value)" /><select v-else :id="`field-${field.id}`" :value="valueByField.get(field.id)?.value ?? ''" :disabled="!canEdit" @change="saveFieldValue(field, ($event.target as HTMLSelectElement).value)"><option value="">Не указано</option><option value="true">Да</option><option value="false">Нет</option></select></div></div>
      </article>
    </div>
    <div v-if="canEdit" class="field-manager"><button class="text-action" type="button" @click="fieldsOpen = !fieldsOpen">{{ fieldsOpen ? 'Скрыть настройки полей' : 'Настроить дополнительные поля' }}</button><div v-if="fieldsOpen" class="field-manager-body"><form class="notes-form" @submit.prevent="saveField"><label for="custom-field-title">Название поля</label><input id="custom-field-title" v-model="fieldForm.title" maxlength="200" required /><label for="custom-field-type">Тип данных</label><select id="custom-field-type" v-model="fieldForm.type"><option value="Text">Текст</option><option value="Number">Число</option><option value="Boolean">Да / нет</option></select><div class="actions"><button class="notes-button dark" type="submit">{{ editingFieldId ? 'Сохранить поле' : 'Создать поле' }}</button><button v-if="editingFieldId" class="notes-button" type="button" @click="resetFieldForm">Отмена</button></div></form><ul v-if="definitions.length" class="plain-list"><li v-for="field in definitions" :key="field.id"><span>{{ field.title }} <small>{{ field.type }}</small></span><span class="actions"><button class="text-action" type="button" @click="editField(field)">Изменить</button><button class="text-action danger" type="button" @click="deleteField(field)">Удалить</button></span></li></ul></div></div>
  </section>
</template>

<style scoped>
.notes-panel{border-top:1px solid #ededeb;margin-top:22px;padding-top:20px;display:grid;gap:14px;min-width:0}.notes-heading,.detail-heading,.subheading{display:flex;align-items:center;justify-content:space-between;gap:10px}.notes-heading h3{font-size:16px;margin:0}.notes-heading p,.muted{font-size:12px;color:#777;line-height:1.5;margin:5px 0 0}.notes-button{min-height:34px;border:1px solid #d5d5d2;border-radius:999px;background:#fff;color:#252525;padding:0 12px;font-size:12px;font-weight:600}.notes-button.dark{background:#242424;color:#fff;border-color:#242424}.notes-form{display:grid;gap:8px}.notes-form h4{font-size:14px;margin:0 0 4px}.notes-form label,.custom-field label{font-size:12px;font-weight:600;color:#444}.notes-form input,.notes-form textarea,.notes-form select,.custom-field input,.custom-field select{width:100%;min-width:0;border:1px solid #d5d5d2;border-radius:8px;padding:9px 10px;background:#fff;color:#222;font:inherit;font-size:13px}.notes-form textarea{resize:vertical}.actions{display:flex;align-items:center;gap:10px;flex-wrap:wrap}.notes-layout{display:grid;gap:12px}.notes-list{display:grid;gap:6px}.note-option{display:grid;gap:4px;text-align:left;border:1px solid #e7e7e5;border-radius:10px;background:#fff;padding:10px 12px;color:#333}.note-option.active{border-color:#777;background:#f7f7f6}.note-option strong{font-size:13px;overflow-wrap:anywhere}.note-option small,.plain-list small{font-size:11px;color:#888}.note-detail{border:1px solid #e7e7e5;border-radius:12px;padding:12px;min-width:0}.detail-heading h4{font-size:14px;margin:0;overflow-wrap:anywhere}.text-action{border:0;background:none;color:#555;padding:2px 0;font:inherit;font-size:12px;text-decoration:underline;text-underline-offset:2px}.danger{color:#98534e}.note-content{font-size:13px;line-height:1.6;color:#555;white-space:pre-wrap;overflow-wrap:anywhere}.subsection{border-top:1px solid #eee;margin-top:14px;padding-top:12px}.subsection h5{font-size:12px;margin:0 0 10px}.plain-list{list-style:none;padding:0;margin:8px 0 0;display:grid;gap:8px}.plain-list li{display:flex;align-items:center;justify-content:space-between;gap:8px;border-bottom:1px solid #f0f0ee;padding-bottom:7px}.plain-list li>span:first-child{display:grid;gap:3px;min-width:0;overflow-wrap:anywhere}.plain-list strong{font-size:12px}.custom-field{display:grid;gap:5px;margin-top:10px}.field-manager{border-top:1px solid #ededeb;padding-top:12px}.field-manager-body{display:grid;gap:14px;margin-top:12px}.field-manager-body .notes-form{border:1px solid #e7e7e5;border-radius:10px;padding:12px}.notes-error,.notes-notice{font-size:12px;line-height:1.5;margin:0}.notes-error{color:#a33b37}.notes-notice{color:#55765d}.visually-hidden{position:absolute;width:1px;height:1px;padding:0;margin:-1px;overflow:hidden;clip:rect(0,0,0,0);white-space:nowrap;border:0}@media(min-width:1100px){.notes-layout{grid-template-columns:minmax(105px,.7fr) minmax(0,1.3fr);align-items:start}}
</style>
