<script setup lang="ts">
import type { Statistics } from '@/types/planning'
defineProps<{ tasks: Statistics['tasks'] }>()
</script>

<template>
  <section class="card">
    <h2>Учебные задачи</h2>
    <dl class="metrics">
      <div>
        <dt>Всего</dt>
        <dd>{{ tasks.totalTasks }}</dd>
      </div>
      <div>
        <dt>Завершено</dt>
        <dd>{{ tasks.completedTasks }}</dd>
      </div>
      <div>
        <dt>Осталось</dt>
        <dd>{{ tasks.incompleteTasks }}</dd>
      </div>
      <div>
        <dt>Просрочено</dt>
        <dd>{{ tasks.overdueTasks }}</dd>
      </div>
    </dl>
    <template v-if="tasks.totalTasks">
      <label class="progress-row"
        >Завершённые задачи<progress :value="tasks.completedTasks" :max="tasks.totalTasks"
      /></label>
      <label class="progress-row"
        >Просроченные задачи<progress :value="tasks.overdueTasks" :max="tasks.totalTasks"
      /></label>
    </template>
    <p v-else class="muted">Добавьте первую задачу, чтобы начать планирование.</p>
  </section>
</template>
