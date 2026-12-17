<script setup lang="ts">
import type { StudyTask } from '@/types/planning'
import { formatDate, priorityLabels, statusLabels } from '@/features/planning/format'
defineProps<{ tasks: StudyTask[] }>()
</script>

<template>
  <p v-if="!tasks.length" class="muted">Задач пока нет.</p>
  <div v-else class="table-scroll">
    <table>
      <thead>
        <tr>
          <th>Задача</th>
          <th>Статус</th>
          <th>Приоритет</th>
          <th>Дедлайн</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="task in tasks" :key="task.id" :class="{ overdue: task.isOverdue }">
          <td>
            <strong>{{ task.title }}</strong>
            <p v-if="task.description" class="muted preserve-lines">{{ task.description }}</p>
          </td>
          <td>{{ statusLabels[task.status] }}</td>
          <td>{{ priorityLabels[task.priority] }}</td>
          <td>
            {{ formatDate(task.dueAt) }}<span v-if="task.isOverdue" class="badge">Просрочена</span>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</template>
