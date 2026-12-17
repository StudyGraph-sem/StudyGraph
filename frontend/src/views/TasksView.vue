<script setup lang="ts">
import { ref } from 'vue'
import { useTasksApi } from '@/api/tasks'
import { useAsyncData } from '@/composables/useAsyncData'
import type { StudyTask, StudyTaskInput, TaskPriority, TaskStatus } from '@/types/planning'
import { formatDate, priorityLabels, statusLabels } from '@/features/planning/format'
import AsyncState from '@/components/AsyncState.vue'
import StudyTaskForm from '@/components/StudyTaskForm.vue'
const api = useTasksApi()
const status = ref<TaskStatus | ''>('')
const priority = ref<TaskPriority | ''>('')
const overdue = ref(false)
const dueDescending = ref(false)
const page = ref(1)
const pageSize = 10
const { data, loading, error, reload } = useAsyncData(() =>
  api.list({
    status: status.value || undefined,
    priority: priority.value || undefined,
    overdue: overdue.value ? true : undefined,
    dueDescending: dueDescending.value,
    page: page.value,
    pageSize,
  }),
)
const editor = ref(false)
const editing = ref<StudyTask | null>(null)
const deleting = ref<StudyTask | null>(null)
const busy = ref(false)
const mutationError = ref('')
async function apply(action: () => Promise<unknown>) {
  if (busy.value) return
  busy.value = true
  mutationError.value = ''
  try {
    await action()
    editor.value = false
    deleting.value = null
    await reload()
    if (page.value > 1 && data.value?.items.length === 0) {
      page.value--
      await reload()
    }
  } catch (cause) {
    mutationError.value = cause instanceof Error ? cause.message : 'Не удалось сохранить изменение.'
  } finally {
    busy.value = false
  }
}
function save(input: StudyTaskInput) {
  void apply(() => (editing.value ? api.update(editing.value.id, input) : api.create(input)))
}
function edit(task: StudyTask | null) {
  editing.value = task
  editor.value = true
  mutationError.value = ''
}
function filter() {
  page.value = 1
  void reload()
}
function askDelete(task: StudyTask) {
  deleting.value = task
  mutationError.value = ''
}
function turnPage(offset: number) {
  page.value += offset
  void reload()
}
</script>

<template>
  <section class="page-heading">
    <div>
      <h1>Мои задачи</h1>
      <p class="muted">Сроки, приоритеты и следующие шаги.</p>
    </div>
    <button class="primary" :disabled="busy" @click="edit(null)">Добавить задачу</button>
  </section>
  <p v-if="mutationError" role="alert" class="notice error-notice">{{ mutationError }}</p>
  <div class="planning-workspace" :class="{ 'with-editor': editor }">
    <aside v-if="editor" class="planning-sidebar" aria-label="Форма задачи">
      <StudyTaskForm
        v-if="editor"
        :key="editing?.id ?? 'new'"
        :task="editing"
        :busy="busy"
        @save="save"
        @cancel="editor = false"
      />
    </aside>
    <div class="planning-main">
      <form class="card filters" @submit.prevent="filter">
        <label
          >Статус<select v-model="status">
            <option value="">Все статусы</option>
            <option v-for="(label, value) in statusLabels" :key="value" :value="value">
              {{ label }}
            </option>
          </select></label
        >
        <label
          >Приоритет<select v-model="priority">
            <option value="">Любой приоритет</option>
            <option v-for="(label, value) in priorityLabels" :key="value" :value="value">
              {{ label }}
            </option>
          </select></label
        >
        <label class="checkbox-label"
          ><input v-model="overdue" type="checkbox" /> Только просроченные</label
        >
        <label
          >Сортировка<select v-model="dueDescending">
            <option :value="false">Ближайшие сроки</option>
            <option :value="true">Поздние сроки</option>
          </select></label
        >
        <button :disabled="loading || busy">Применить</button>
      </form>
      <AsyncState :loading="loading" :error="error" @retry="reload" />
      <section v-if="data" class="card" :aria-busy="loading">
        <p v-if="!data.items.length" class="muted">Задач с такими условиями пока нет.</p>
        <article
          v-for="task in data.items"
          :key="task.id"
          class="task-item"
          :class="{ overdue: task.isOverdue }"
        >
          <div class="row-between">
            <h2>{{ task.title }}</h2>
            <span class="badge">{{ priorityLabels[task.priority] }}</span>
          </div>
          <p v-if="task.description" class="preserve-lines">{{ task.description }}</p>
          <p class="muted">
            {{ statusLabels[task.status] }} · {{ formatDate(task.dueAt) }}
            <strong v-if="task.isOverdue">· Просрочена</strong>
          </p>
          <p v-if="task.completedAt" class="muted">Завершена {{ formatDate(task.completedAt) }}</p>
          <div class="actions">
            <button
              :disabled="busy || loading"
              @click="
                apply(() => api.status(task.id, task.status === 'Completed' ? 'Todo' : 'Completed'))
              "
            >
              {{ task.status === 'Completed' ? 'Открыть снова' : 'Завершить' }}
            </button>
            <button
              v-if="task.status === 'Todo'"
              :disabled="busy || loading"
              @click="apply(() => api.status(task.id, 'InProgress'))"
            >
              Начать
            </button>
            <button :disabled="busy || loading" @click="edit(task)">Изменить</button>
            <button :disabled="busy || loading" @click="askDelete(task)">Удалить</button>
          </div>
        </article>
        <div
          v-if="deleting"
          role="alertdialog"
          aria-label="Подтверждение удаления задачи"
          class="notice"
        >
          <p>Удалить задачу «{{ deleting.title }}»? Отменить удаление будет нельзя.</p>
          <button :disabled="busy" @click="apply(() => api.remove(deleting!.id))">
            Подтвердить удаление</button
          ><button :disabled="busy" @click="deleting = null">Отмена</button>
        </div>
        <nav aria-label="Страницы задач" class="actions">
          <button :disabled="page === 1 || loading || busy" @click="turnPage(-1)">Назад</button
          ><span>Страница {{ page }} · Всего {{ data.totalCount }}</span
          ><button
            :disabled="page * pageSize >= data.totalCount || loading || busy"
            @click="turnPage(1)"
          >
            Далее
          </button>
        </nav>
      </section>
    </div>
  </div>
</template>

<style scoped>
.filters select{
  appearance:none;
  padding-right:40px;
  background-image:url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='8' viewBox='0 0 12 8' fill='none'%3E%3Cpath d='m1 1 5 5 5-5' stroke='%23252525' stroke-width='1.5' stroke-linecap='round' stroke-linejoin='round'/%3E%3C/svg%3E");
  background-repeat:no-repeat;
  background-position:right 14px center;
}
</style>
