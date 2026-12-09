<script setup lang="ts">
import type { ProgressReport } from '@/types/planning'
import { formatDate } from '@/features/planning/format'
import ProgressSummary from './ProgressSummary.vue'
import TaskStatistics from './TaskStatistics.vue'
import TaskTable from './TaskTable.vue'
defineProps<{ report: ProgressReport }>()
</script>

<template>
  <article class="report-document">
    <section class="card">
      <p class="eyebrow">StudyGraph</p>
      <h2>{{ report.title }}</h2>
      <p>{{ report.user.displayName }}</p>
      <p v-if="report.scopeTitle">{{ report.scopeTitle }}</p>
      <p class="muted">Сформирован {{ formatDate(report.statistics.generatedAt) }}</p>
    </section>
    <ProgressSummary :learning="report.statistics.learning" />
    <p class="notice">{{ report.taskScopeDescription }}</p>
    <TaskStatistics :tasks="report.statistics.tasks" />
    <section class="card">
      <h2>Задачи и дедлайны</h2>
      <TaskTable :tasks="report.tasks" />
    </section>
  </article>
</template>
