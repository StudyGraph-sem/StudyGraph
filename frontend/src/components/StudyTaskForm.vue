<script setup lang="ts">
import { ref, watch } from 'vue'
import type { StudyTask, StudyTaskInput, TaskPriority } from '@/types/planning'
import { localDateInput, priorityLabels } from '@/features/planning/format'
const props = defineProps<{ task: StudyTask | null; busy: boolean }>()
const emit = defineEmits<{ save: [input: StudyTaskInput]; cancel: [] }>()
const title = ref('')
const description = ref('')
const priority = ref<TaskPriority>('Normal')
const dueAt = ref('')
watch(
  () => props.task,
  (task) => {
    title.value = task?.title ?? ''
    description.value = task?.description ?? ''
    priority.value = task?.priority ?? 'Normal'
    dueAt.value = localDateInput(task?.dueAt ?? null)
  },
  { immediate: true },
)
function save() {
  if (!title.value.trim()) return
  emit('save', {
    title: title.value.trim(),
    description: description.value.trim() || null,
    priority: priority.value,
    dueAt: dueAt.value ? new Date(dueAt.value).toISOString() : null,
  })
}
</script>

<template>
  <form class="card" @submit.prevent="save">
    <h2>{{ task ? 'Изменить задачу' : 'Новая задача' }}</h2>
    <fieldset :disabled="busy" class="form-grid">
      <label for="task-title">Название</label
      ><input id="task-title" v-model="title" required maxlength="200" pattern=".*\S.*" />
      <label for="task-description">Описание</label
      ><textarea id="task-description" v-model="description" maxlength="5000" rows="3" />
      <label for="task-priority">Приоритет</label
      ><select id="task-priority" v-model="priority">
        <option v-for="(label, value) in priorityLabels" :key="value" :value="value">
          {{ label }}
        </option>
      </select>
      <label for="task-due">Дедлайн по вашему местному времени</label
      ><input id="task-due" v-model="dueAt" type="datetime-local" />
      <div class="actions">
        <button class="primary" type="submit">{{ busy ? 'Сохраняем…' : 'Сохранить задачу' }}</button
        ><button type="button" @click="emit('cancel')">Отмена</button>
      </div>
    </fieldset>
  </form>
</template>
