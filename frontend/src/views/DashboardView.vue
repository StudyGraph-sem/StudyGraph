<script setup lang="ts">
import { useAuthStore } from '@/stores/auth'
import { useLearningApi } from '@/api/learning'
import { useTasksApi } from '@/api/tasks'
import { useAsyncData } from '@/composables/useAsyncData'
import AsyncState from '@/components/AsyncState.vue'
import ProgressSummary from '@/components/ProgressSummary.vue'
import TaskStatistics from '@/components/TaskStatistics.vue'
import TaskTable from '@/components/TaskTable.vue'
const auth = useAuthStore()
const api = useLearningApi()
const tasksApi = useTasksApi()
const { data, loading, error, reload } = useAsyncData(async () => {
  const [statistics, tasks] = await Promise.all([
    api.statistics(),
    tasksApi.list({ page: 1, pageSize: 5 }),
  ])
  return { statistics, tasks }
})
</script>

<template>
  <section class="page-heading">
    <div>
      <h1>Здравствуйте, {{ auth.user?.displayName }}.</h1>
      <p class="muted">Всё важное для вашего обучения — в одном месте.</p>
    </div>
    <RouterLink class="button primary" to="/tasks">Запланировать задачу</RouterLink>
  </section>
  <AsyncState :loading="loading" :error="error" @retry="reload" />
  <template v-if="data">
    <div class="overview-grid">
      <div>
        <ProgressSummary :learning="data.statistics.learning" />
        <section class="card">
          <div class="row-between">
            <h2>Ближайшие дедлайны</h2>
            <RouterLink to="/tasks">Все задачи</RouterLink>
          </div>
          <p v-if="!data.statistics.tasks.upcomingDeadlines.length" class="muted">
            Предстоящих дедлайнов нет.
          </p>
          <TaskTable v-else :tasks="data.statistics.tasks.upcomingDeadlines" />
        </section>
        <section class="card">
          <h2>Ваши задачи</h2>
          <TaskTable :tasks="data.tasks.items" />
        </section>
      </div>
      <aside aria-label="Статистика задач">
        <TaskStatistics :tasks="data.statistics.tasks" />
        <section class="card">
          <h2>Следующий шаг</h2>
          <p class="muted">Выберите тему в своём роадмапе или запланируйте задачу.</p>
          <RouterLink class="button primary" to="/subjects">К предметам</RouterLink>
        </section>
      </aside>
    </div>
  </template>
</template>
