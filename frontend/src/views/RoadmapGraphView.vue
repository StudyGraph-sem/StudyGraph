<script setup lang="ts">
import { computed, onBeforeUnmount, reactive, ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { ApiError } from '@/api/http'
import { useGraphApi } from '@/api/graph'
import GraphCanvas from '@/features/graph/GraphCanvas.vue'
import TopicChat from '@/features/graph/TopicChat.vue'
import NotesPanel from '@/features/notes/NotesPanel.vue'
import type { Point } from '@/features/graph/layout'
import { levelColor } from '@/features/graph/colors'
import type { RoadmapGraph, StudyStatus, Topic, TopicInput } from '@/types/graph'
import type { RoadmapSummary, Subject } from '@/types/subjects'

const route = useRoute()
const api = useGraphApi()
const roadmapId = computed(() => String(route.params.roadmapId ?? ''))
const roadmap = ref<RoadmapSummary | null>(null)
const subject = ref<Subject | null>(null)
const graph = ref<RoadmapGraph | null>(null)
const loading = ref(true)
const busy = ref(false)
const chatOpen = ref(false)
const loadError = ref('')
const actionError = ref('')
const notice = ref('')
const copiedRoadmapId = ref<string | null>(null)
const selectedTopicId = ref<string | null>(null)
const selectedLink = ref<{ parentId: string; childId: string } | null>(null)
const selectedTopic = computed(() => graph.value?.topics.find((topic) => topic.id === selectedTopicId.value) ?? null)
const selectedLinkKey = computed(() => selectedLink.value ? `${selectedLink.value.parentId}:${selectedLink.value.childId}` : null)
const hasChildren = computed(() => !!selectedTopic.value && !!graph.value?.links.some((link) => link.parentTopicId === selectedTopic.value!.id))
const canEdit = computed(() => subject.value?.canManage === true)
const canvas = ref<InstanceType<typeof GraphCanvas> | null>(null)
const mode = ref<'details' | 'topic-create' | 'topic-edit' | 'topic-delete' | 'link-create' | 'link-delete'>('details')
const topicForm = reactive({ title: '', description: '', level: '1' })
const levels = computed(() => [...new Set(graph.value?.topics.map((topic) => topic.level).filter((level): level is number => level !== null) ?? [])].sort((a, b) => a - b))
const linkForm = reactive({ parentId: '', childId: '' })
let loadVersion = 0

function errorMessage(cause: unknown, action: 'load' | 'topic' | 'topic-delete' | 'link' | 'move' | 'status' | 'copy') {
  if (cause instanceof ApiError) {
    if (cause.status === 0) return 'Не удалось связаться с сервером. Проверь подключение и попробуй снова.'
    if (cause.status === 401) return 'Сессия закончилась. Войди снова.'
    if (cause.status === 403) return 'У тебя нет доступа к этому действию.'
    if (cause.status === 404) return 'Роадмап или тема не найдены. Обнови страницу.'
    if (cause.status === 409 && action === 'link') return 'Связь не создана: проверь, нет ли у подтемы другого родителя и не получится ли цикл.'
    if (cause.status === 409 && action === 'topic-delete') return 'Не удалось удалить тему. Проверь, нет ли у неё заметок.'
    if (cause.status === 409 && action === 'status') return 'Статус темы с подтемами определяется автоматически.'
    if (cause.status === 400 && action === 'topic') return 'Проверь название и уровень темы.'
  }
  if (action === 'load') return 'Не удалось загрузить роадмап. Попробуй снова.'
  if (action === 'move') return 'Не удалось сохранить положение темы. Попробуй ещё раз.'
  if (action === 'copy') return 'Не удалось создать копию роадмапа. Попробуй ещё раз.'
  return 'Не удалось выполнить действие. Попробуй снова.'
}

async function load() {
  const version = ++loadVersion
  const id = roadmapId.value
  loading.value = true
  busy.value = false
  loadError.value = ''
  actionError.value = ''
  notice.value = ''
  copiedRoadmapId.value = null
  selectedTopicId.value = null
  selectedLink.value = null
  mode.value = 'details'
  try {
    const sharedSubjectId = typeof route.query?.subject === 'string' ? route.query.subject : ''
    const [loadedRoadmap, loadedGraph] = await Promise.all([api.roadmap(id, sharedSubjectId), api.graph(id, sharedSubjectId)])
    const loadedSubject = await api.subject(loadedRoadmap.subjectId)
    if (version !== loadVersion) return
    roadmap.value = loadedRoadmap
    graph.value = loadedGraph
    subject.value = loadedSubject
  } catch (cause) {
    if (version === loadVersion) loadError.value = errorMessage(cause, 'load')
  } finally {
    if (version === loadVersion) loading.value = false
  }
}
watch(roadmapId, load, { immediate: true })
onBeforeUnmount(() => { loadVersion++ })

async function refreshGraph() {
  graph.value = await api.graph(roadmapId.value, typeof route.query?.subject === 'string' ? route.query.subject : '')
}
async function copyRoadmap() {
  const source = roadmap.value
  const sourceSubject = subject.value
  if (!source || !sourceSubject || canEdit.value || busy.value || copiedRoadmapId.value) return
  const version = loadVersion
  busy.value = true
  actionError.value = ''
  notice.value = ''
  try {
    const result = await api.copy(source.id, sourceSubject.id)
    if (version === loadVersion) copiedRoadmapId.value = result.roadmap.id
  } catch (cause) {
    if (version === loadVersion) actionError.value = errorMessage(cause, 'copy')
  } finally {
    if (version === loadVersion) busy.value = false
  }
}
async function perform<T>(action: () => Promise<T>, actionKind: 'topic' | 'topic-delete' | 'link' | 'status', after: (result: T) => void) {
  if (busy.value) return
  busy.value = true
  actionError.value = ''
  notice.value = ''
  try {
    const result = await action()
    after(result)
    try { await refreshGraph() }
    catch { notice.value = 'Изменение сохранено, но граф не обновился. Обнови страницу.' }
  } catch (cause) {
    actionError.value = errorMessage(cause, actionKind)
  } finally {
    busy.value = false
  }
}
function chooseTopic(id: string | null) {
  if (busy.value) return
  selectedTopicId.value = id
  selectedLink.value = null
  mode.value = 'details'
  actionError.value = ''
  notice.value = ''
}
function chooseLink(parentId: string, childId: string) {
  if (busy.value) return
  selectedTopicId.value = null
  selectedLink.value = { parentId, childId }
  mode.value = 'details'
  actionError.value = ''
  notice.value = ''
}
function beginCreateTopic() {
  if (!canEdit.value || busy.value) return
  chatOpen.value = false
  topicForm.title = ''
  topicForm.description = ''
  topicForm.level = '1'
  actionError.value = ''
  notice.value = ''
  mode.value = 'topic-create'
}
function beginEditTopic() {
  if (!canEdit.value || !selectedTopic.value || busy.value) return
  topicForm.title = selectedTopic.value.title
  topicForm.description = selectedTopic.value.description ?? ''
  topicForm.level = selectedTopic.value.level === null ? '' : String(selectedTopic.value.level)
  actionError.value = ''
  notice.value = ''
  mode.value = 'topic-edit'
}
function closePanel() { mode.value = 'details'; actionError.value = ''; notice.value = '' }
function inputFor(topic: Topic, position?: Point): TopicInput {
  return { title: topic.title, description: topic.description, importanceWeight: topic.importanceWeight, level: topic.level, positionX: position?.x ?? topic.positionX, positionY: position?.y ?? topic.positionY }
}
async function saveTopic() {
  if (!canEdit.value || !['topic-create', 'topic-edit'].includes(mode.value)) return
  const title = topicForm.title.trim()
  if (!title) { actionError.value = 'Введи название темы.'; return }
  const level = topicForm.level === '' ? null : Number(topicForm.level)
  if (level !== null && (!Number.isSafeInteger(level) || level < 1 || level > 2147483647)) { actionError.value = 'Укажи корректный уровень темы.'; return }
  const current = mode.value === 'topic-edit' ? selectedTopic.value : null
  if (mode.value === 'topic-edit' && !current) return
  const input: TopicInput = { title, description: topicForm.description.trim() || null, level, importanceWeight: current?.importanceWeight ?? 1, positionX: current?.positionX ?? null, positionY: current?.positionY ?? null }
  await perform(() => current ? api.updateTopic(current.id, input) : api.createTopic(roadmapId.value, input), 'topic', (topic) => {
    selectedTopicId.value = topic.id
    selectedLink.value = null
    mode.value = 'details'
  })
}
async function deleteTopic() {
  const topic = selectedTopic.value
  if (!canEdit.value || !topic || mode.value !== 'topic-delete') return
  await perform(() => api.deleteTopic(topic.id), 'topic-delete', () => { selectedTopicId.value = null; mode.value = 'details' })
}
function beginLink() {
  if (!canEdit.value || busy.value) return
  chatOpen.value = false
  linkForm.parentId = selectedTopicId.value ?? ''
  linkForm.childId = ''
  actionError.value = ''
  notice.value = ''
  mode.value = 'link-create'
}
async function createLink() {
  if (!canEdit.value || mode.value !== 'link-create') return
  if (!linkForm.parentId || !linkForm.childId) { actionError.value = 'Выбери тему и её подтему.'; return }
  if (linkForm.parentId === linkForm.childId) { actionError.value = 'Тема не может быть связана сама с собой.'; return }
  await perform(() => api.createLink(roadmapId.value, linkForm.parentId, linkForm.childId), 'link', () => { selectedTopicId.value = linkForm.childId; selectedLink.value = null; mode.value = 'details' })
}
async function deleteLink() {
  const link = selectedLink.value
  if (!canEdit.value || !link || mode.value !== 'link-delete') return
  await perform(() => api.deleteLink(roadmapId.value, link.parentId, link.childId), 'link', () => { selectedLink.value = null; mode.value = 'details' })
}
async function updateStatus(status: StudyStatus) {
  const topic = selectedTopic.value
  if (!canEdit.value || !topic || hasChildren.value) return
  await perform(() => api.updateStatus(topic.id, status), 'status', () => {})
}
function onStatusChange(event: Event) {
  const control = event.target as HTMLSelectElement
  const status = control.value as StudyStatus
  if (selectedTopic.value) control.value = selectedTopic.value.studyStatus
  void updateStatus(status)
}
async function moveTopic(id: string, point: Point, previous: Point) {
  const topic = graph.value?.topics.find((item) => item.id === id)
  if (!canEdit.value || busy.value || !topic) { canvas.value?.resetPosition(id, previous); return }
  const position = { x: Math.round(point.x * 1000) / 1000, y: Math.round(point.y * 1000) / 1000 }
  if (!Number.isFinite(position.x) || !Number.isFinite(position.y) || Math.abs(position.x) > 999999999.999 || Math.abs(position.y) > 999999999.999) {
    canvas.value?.resetPosition(id, previous)
    actionError.value = 'Не удалось сохранить положение темы. Перемести её ближе к центру.'
    return
  }
  busy.value = true
  actionError.value = ''
  notice.value = ''
  try {
    await api.updateTopic(id, inputFor(topic, position))
    if (graph.value) graph.value = { ...graph.value, topics: graph.value.topics.map((item) => item.id === id ? { ...item, positionX: position.x, positionY: position.y } : item) }
  } catch (cause) {
    canvas.value?.resetPosition(id, previous)
    actionError.value = errorMessage(cause, 'move')
  } finally { busy.value = false }
}
function nameOf(id: string) { return graph.value?.topics.find((topic) => topic.id === id)?.title ?? 'Тема' }
function statusOf(topic: Topic) {
  if (topic.isCompleted) return 'Пройдена'
  if (graph.value?.links.some((link) => link.parentTopicId === topic.id)) return 'Не завершена'
  return topic.studyStatus === 'in_progress' ? 'В процессе' : 'Не начата'
}
function levelOf(topic: Topic) { return topic.level === null ? 'Уровень не указан' : `Уровень ${topic.level}` }
</script>

<template>
  <div class="graph-page">
    <div class="breadcrumbs"><RouterLink to="/subjects">Предметы</RouterLink><span>/</span><RouterLink v-if="subject && route.query?.subject === subject.id" :to="`/subjects/${subject.id}`">{{ subject.title }}</RouterLink><span v-else-if="subject">{{ subject.title }}</span><span v-if="subject">/</span><strong>{{ roadmap?.title ?? 'Роадмап' }}</strong></div>
    <p v-if="loading" class="state" role="status">Загружаем роадмап…</p>
    <div v-else-if="loadError" class="state" role="alert"><p>{{ loadError }}</p><button class="button" type="button" @click="load">Попробовать снова</button></div>
    <template v-else-if="roadmap && graph">
      <div class="page-heading"><div><h1>{{ roadmap.title }}</h1><p>{{ graph.isCompleted ? 'Роадмап завершён' : canEdit ? 'Твоя карта обучения' : 'Роадмап для просмотра' }}</p></div><div class="toolbar"><button class="button" type="button" @click="chatOpen = true">Спросить помощника</button><template v-if="canEdit"><button class="button" type="button" :disabled="busy || graph.topics.length < 2" @click="beginLink">Добавить связь</button><button class="button dark" type="button" :disabled="busy" @click="beginCreateTopic">＋ Добавить тему</button></template><button v-else-if="!copiedRoadmapId" class="button dark" type="button" :disabled="busy" @click="copyRoadmap">{{ busy ? 'Создаём копию…' : 'Скопировать себе' }}</button></div></div>
      <div v-if="!canEdit && !copiedRoadmapId" class="notice">Копия появится в новом личном предмете. Темы и связи сохранятся, прогресс начнётся заново; заметки не копируются.</div>
      <div v-if="copiedRoadmapId" class="notice" role="status">Копия создана в твоих предметах. <RouterLink :to="`/roadmaps/${copiedRoadmapId}`">Открыть копию</RouterLink></div>
      <div v-if="notice" class="notice" role="status">{{ notice }}</div>
      <div v-if="actionError && mode === 'details'" class="action-error top-error" role="alert">{{ actionError }}</div>
      <div class="workspace">
        <section class="graph-box" aria-labelledby="graph-heading"><div class="graph-header"><div><h2 id="graph-heading">Карта тем</h2><p>Выбери тему или связь на графе</p></div><span class="count">{{ graph.topics.length }} тем</span></div>
          <div class="canvas-area"><GraphCanvas ref="canvas" :graph="graph" :can-edit="canEdit" :busy="busy" :selected-topic-id="selectedTopicId" :selected-link-key="selectedLinkKey" @select-topic="chooseTopic" @select-link="chooseLink" @moved="moveTopic" /><div v-if="!graph.topics.length" class="empty-graph"><strong>Здесь появится граф</strong><span v-if="canEdit">Добавь первую тему, чтобы начать.</span><span v-else>В роадмапе пока нет тем.</span></div></div>
          <div class="legend"><strong v-if="levels.length">Уровень темы</strong><span v-for="level in levels" :key="level"><i class="color" :style="{ backgroundColor: levelColor(level) }"></i>{{ level }}</span><span class="legend-done">✓ — пройденная тема</span></div>
        </section>
        <aside class="panel">
          <TopicChat v-if="chatOpen" :topic="selectedTopic" :subject-id="subject?.id ?? ''" @close="chatOpen = false" />
          <template v-else>
          <form v-if="mode === 'topic-create' || mode === 'topic-edit'" class="editor-form" @submit.prevent="saveTopic"><h2>{{ mode === 'topic-create' ? 'Новая тема' : 'Изменить тему' }}</h2><label for="topic-title">Название</label><input id="topic-title" v-model="topicForm.title" required maxlength="200" :disabled="busy" autocomplete="off" /><label for="topic-description">Описание <span>необязательно</span></label><textarea id="topic-description" v-model="topicForm.description" rows="3" :disabled="busy"></textarea><label for="topic-level">Уровень темы</label><input id="topic-level" v-model="topicForm.level" type="number" min="1" max="2147483647" step="1" :disabled="busy" /><p v-if="actionError" class="action-error" role="alert">{{ actionError }}</p><div class="form-actions"><button class="button dark" type="submit" :disabled="busy">{{ busy ? 'Сохраняем…' : 'Сохранить' }}</button><button class="button" type="button" :disabled="busy" @click="closePanel">Отмена</button></div></form>
          <form v-else-if="mode === 'link-create'" class="editor-form" @submit.prevent="createLink"><h2>Новая связь</h2><p class="hint">Связь ведёт от темы к её подтеме.</p><label for="link-parent">Тема</label><select id="link-parent" v-model="linkForm.parentId" required :disabled="busy"><option value="" disabled>Выбери тему</option><option v-for="topic in graph.topics" :key="topic.id" :value="topic.id">{{ topic.title }}</option></select><label for="link-child">Подтема</label><select id="link-child" v-model="linkForm.childId" required :disabled="busy"><option value="" disabled>Выбери подтему</option><option v-for="topic in graph.topics" :key="topic.id" :value="topic.id">{{ topic.title }}</option></select><p v-if="actionError" class="action-error" role="alert">{{ actionError }}</p><div class="form-actions"><button class="button dark" type="submit" :disabled="busy">{{ busy ? 'Сохраняем…' : 'Создать связь' }}</button><button class="button" type="button" :disabled="busy" @click="closePanel">Отмена</button></div></form>
          <div v-else-if="mode === 'topic-delete' && selectedTopic" class="confirmation"><h2>Удалить тему?</h2><p>Удалить «{{ selectedTopic.title }}»? Её связи с другими темами тоже удалятся.</p><p v-if="actionError" class="action-error" role="alert">{{ actionError }}</p><div class="form-actions"><button class="button dark" type="button" :disabled="busy" @click="deleteTopic">{{ busy ? 'Удаляем…' : 'Удалить' }}</button><button class="button" type="button" :disabled="busy" @click="closePanel">Отмена</button></div></div>
          <div v-else-if="mode === 'link-delete' && selectedLink" class="confirmation"><h2>Удалить связь?</h2><p>{{ nameOf(selectedLink.parentId) }} — {{ nameOf(selectedLink.childId) }}</p><p v-if="actionError" class="action-error" role="alert">{{ actionError }}</p><div class="form-actions"><button class="button dark" type="button" :disabled="busy" @click="deleteLink">{{ busy ? 'Удаляем…' : 'Удалить' }}</button><button class="button" type="button" :disabled="busy" @click="closePanel">Отмена</button></div></div>
          <template v-else><div class="panel-heading"><h2>{{ selectedLink ? 'Связь' : 'О теме' }}</h2></div>
            <template v-if="selectedTopic"><h3>{{ selectedTopic.title }}</h3><span class="level-label">{{ levelOf(selectedTopic) }}</span><p v-if="selectedTopic.description" class="description">{{ selectedTopic.description }}</p><div class="divider"></div><p class="status-row"><span>Статус</span><strong>{{ statusOf(selectedTopic) }}</strong></p><p v-if="hasChildren" class="hint">Завершение рассчитывается по подтемам.</p><div v-else-if="canEdit" class="status-control"><label for="topic-status">Изменить статус</label><select id="topic-status" :value="selectedTopic.studyStatus" :disabled="busy" @change="onStatusChange"><option value="not_started">Не начата</option><option value="in_progress">В процессе</option><option value="completed">Пройдена</option></select></div><div v-if="canEdit" class="panel-actions"><button class="button" type="button" :disabled="busy" @click="beginEditTopic">Изменить тему</button><button class="text-button danger" type="button" :disabled="busy" @click="mode = 'topic-delete'">Удалить тему</button></div><NotesPanel :topic-id="selectedTopic.id" :subject-id="subject?.id ?? ''" :can-edit="canEdit"/></template>
            <template v-else-if="selectedLink"><p class="description">{{ nameOf(selectedLink.parentId) }} — {{ nameOf(selectedLink.childId) }}</p><p class="hint">Связь от темы к подтеме.</p><button v-if="canEdit" class="button" type="button" :disabled="busy" @click="mode = 'link-delete'">Удалить связь</button></template>
            <p v-else class="hint panel-intro">Выбери тему на графе или в списке ниже.</p>
            <div v-if="graph.topics.length" class="accessible-list"><details><summary>Выбрать тему</summary><select id="topic-picker" aria-label="Выбрать тему" :value="selectedTopicId ?? ''" :disabled="busy" @change="chooseTopic(($event.target as HTMLSelectElement).value || null)"><option value="">Не выбрана</option><option v-for="topic in graph.topics" :key="topic.id" :value="topic.id">{{ topic.title }}</option></select></details><details v-if="graph.links.length"><summary>Связи</summary><ul><li v-for="link in graph.links" :key="`${link.parentTopicId}:${link.childTopicId}`"><button type="button" class="text-button" :disabled="busy" @click="chooseLink(link.parentTopicId, link.childTopicId)">{{ nameOf(link.parentTopicId) }} → {{ nameOf(link.childTopicId) }}</button></li></ul></details></div>
          </template>
          </template>
        </aside>
      </div>
    </template>
  </div>
</template>

<style>
main:has(.graph-page){max-width:none}
@media(min-width:1001px) and (min-height:600px){body:has(.graph-page){overflow:hidden}main:has(.graph-page){height:calc(100vh - 74px);height:calc(100dvh - 74px);overflow:hidden}}
</style>
<style scoped>
.accessible-list details select{margin-top:8px}
.graph-page,.graph-page *{box-sizing:border-box}.graph-page{max-width:1510px;margin:auto;padding:28px 5% 50px}.breadcrumbs{display:flex;gap:10px;align-items:center;font-size:13px;color:#777;margin-bottom:20px}.breadcrumbs a{color:#777;text-decoration:none}.breadcrumbs a:hover{text-decoration:underline}.breadcrumbs strong{color:#333;overflow-wrap:anywhere}.page-heading{display:flex;align-items:end;justify-content:space-between;gap:18px;margin-bottom:22px}.page-heading h1{font-size:clamp(28px,3vw,40px);line-height:1.15;letter-spacing:-1.3px;margin:0;overflow-wrap:anywhere}.page-heading p{color:#777;font-size:14px;margin:8px 0 0}.toolbar,.form-actions{display:flex;gap:8px;flex-wrap:wrap}.button{min-height:42px;border:1px solid #d5d5d2;border-radius:999px;background:#fff;color:#252525;padding:0 18px;font-size:13px;font-weight:bold;margin:0}.button:hover{border-color:#666}.button.dark{background:#242424;color:#fff;border-color:#242424}.button:disabled,.text-button:disabled{opacity:.55;cursor:wait}.state{background:#eee;border-radius:22px;padding:24px}.workspace{display:grid;grid-template-columns:minmax(0,1.7fr) minmax(280px,.65fr);gap:20px;align-items:stretch}.graph-box{display:flex;flex-direction:column;min-width:0;min-height:500px;background:#fff;border:1px solid #e7e7e5;border-radius:25px;overflow:hidden}.graph-header{padding:18px 22px;display:flex;justify-content:space-between;align-items:center;gap:12px;border-bottom:1px solid #ededeb}.graph-header h2,.panel h2{font-size:16px;margin:0}.graph-header p,.hint{font-size:13px;color:#777;line-height:1.5;margin:6px 0 0}.count{font-size:12px;color:#777;white-space:nowrap}.canvas-area{position:relative;min-height:360px;flex:1;display:flex}.empty-graph{position:absolute;inset:0;display:flex;flex-direction:column;align-items:center;justify-content:center;gap:8px;pointer-events:none;color:#777;font-size:13px}.empty-graph strong{color:#333;font-size:16px}.legend{display:flex;align-items:center;gap:15px;flex-wrap:wrap;padding:13px 22px;font-size:12px;color:#777}.legend{max-height:75px;overflow:auto;flex-shrink:0}.legend strong{color:#444}.color{display:inline-block;width:10px;height:10px;border-radius:3px;margin-right:5px}.level-one{background:#a5c4d5}.level-two{background:#9fc6b1}.level-three{background:#dec29b}.legend-done{margin-left:auto}.panel{background:#fff;border:1px solid #e8e8e6;border-radius:25px;padding:24px;min-width:0;overflow:auto}.panel h3{font-size:23px;margin:24px 0 10px;overflow-wrap:anywhere}.panel-intro{margin-top:20px}.description{font-size:14px;line-height:1.6;color:#777;white-space:pre-wrap;overflow-wrap:anywhere}.level-label{display:inline-block;background:#ededeb;border-radius:999px;padding:6px 9px;font-size:12px;color:#555}.divider{height:1px;background:#ededeb;margin:20px 0}.status-row{display:flex;justify-content:space-between;gap:10px;color:#777;font-size:13px}.status-row strong{color:#333}.status-control,.accessible-list{display:grid;gap:8px;margin-top:18px}.status-control label,.accessible-list label,.editor-form label{font-size:13px;font-weight:bold}.status-control select,.accessible-list select,.editor-form select,.editor-form input,.editor-form textarea{width:100%;font:inherit;font-size:14px;color:#222;border:1px solid #cfcfcd;border-radius:8px;padding:10px;background:white}.panel-actions{display:grid;gap:10px;margin-top:20px}.text-button{border:0;background:none;color:#555;text-align:left;font-size:13px;padding:5px 0;margin:0;overflow-wrap:anywhere}.danger{color:#875454;text-align:center}.accessible-list{border-top:1px solid #ededeb;padding-top:18px}.accessible-list details{font-size:13px;color:#555}.accessible-list summary{cursor:pointer}.accessible-list ul{list-style:none;padding:0;margin:8px 0}.accessible-list li{border-bottom:1px solid #eee}.editor-form{display:grid;gap:10px}.editor-form h2{margin-bottom:10px}.editor-form label{margin-top:5px}.editor-form label span{font-weight:normal;color:#888}.editor-form textarea{resize:vertical}.form-actions{margin-top:14px}.confirmation p{font-size:14px;line-height:1.5;overflow-wrap:anywhere}.action-error{font-size:13px;line-height:1.5;color:#a33b37}.top-error,.notice{margin:0 0 12px}.notice{font-size:13px;color:#555}
@media(min-width:1001px) and (min-height:600px){.graph-page{height:100%;display:flex;flex-direction:column;padding-top:20px;padding-bottom:24px}.breadcrumbs,.page-heading,.notice,.top-error{flex-shrink:0}.workspace{flex:1;min-height:0}.graph-box{min-height:0}.canvas-area{min-height:0}.panel{min-height:0}}
@media(max-width:1000px){.workspace{grid-template-columns:1fr}.graph-box{min-height:500px}.panel{min-height:0}}
@media(max-width:650px){.graph-page{padding:24px 16px 40px}.page-heading{align-items:flex-start;flex-direction:column}.graph-box{min-height:440px}.canvas-area{min-height:300px}.panel{padding:20px}.breadcrumbs{flex-wrap:wrap}}
</style>
