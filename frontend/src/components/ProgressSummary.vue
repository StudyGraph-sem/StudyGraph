<script setup lang="ts">
import type { LearningStatistics } from '@/types/planning'
import ProgressRing from './ProgressRing.vue'
defineProps<{ learning: LearningStatistics }>()
</script>

<template>
  <section class="card">
    <h2>Прогресс обучения</h2>
    <template v-if="learning.isAvailable && learning.percentage !== null">
      <ProgressRing :percentage="learning.percentage" />
      <p class="muted">
        Завершено {{ learning.completedTopics }} из {{ learning.totalTopics }} тем. Осталось
        {{ learning.incompleteTopics }}.
      </p>
      <p class="muted">Процент рассчитан сервером с учётом веса каждой темы.</p>
      <div class="two-columns">
        <section
          v-for="group in [
            { title: 'По предметам', items: learning.subjects },
            { title: 'По роадмапам', items: learning.roadmaps },
          ]"
          :key="group.title"
        >
          <h3>{{ group.title }}</h3>
          <p v-if="!group.items?.length" class="muted">Пока нет данных.</p>
          <div v-for="scope in group.items" :key="scope.id" class="progress-row">
            <div class="row-between">
              <span
                ><RouterLink
                  v-if="group.title === 'По роадмапам'"
                  :to="{ path: '/reports', query: { roadmapId: scope.id } }"
                  >{{ scope.title }}</RouterLink
                ><template v-else>{{ scope.title }}</template></span
              ><strong
                >{{
                  scope.percentage.toLocaleString('ru-RU', { maximumFractionDigits: 1 })
                }}%</strong
              >
            </div>
            <progress
              :aria-label="`${group.title}: ${scope.title}`"
              :value="scope.percentage"
              max="100"
            />
            <small class="muted">{{ scope.completedTopics }} / {{ scope.totalTopics }} тем</small>
          </div>
        </section>
      </div>
    </template>
    <p v-else class="notice">
      {{ learning.unavailableReason || 'Данные прогресса пока недоступны.' }}
    </p>
  </section>
</template>
