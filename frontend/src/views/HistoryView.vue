<script setup lang="ts">
import { ref } from 'vue'
import { useLearningApi } from '@/api/learning'
import { useAsyncData } from '@/composables/useAsyncData'
import { formatDate } from '@/features/planning/format'
import AsyncState from '@/components/AsyncState.vue'
const api = useLearningApi()
const page = ref(1)
const { data, loading, error, reload } = useAsyncData(() => api.history(page.value))
function turnPage(offset: number) {
  page.value += offset
  void reload()
}
</script>

<template>
  <section class="page-heading">
    <div>
      <h1>История прогресса</h1>
      <p class="muted">
        Подтверждённые завершения тем. Новое событие может появиться с небольшой задержкой.
      </p>
    </div>
    <button :disabled="loading" @click="reload">Обновить</button>
  </section>
  <AsyncState :loading="loading" :error="error" @retry="reload" />
  <section v-if="data" class="card">
    <p v-if="!data.items.length" class="muted">
      История пока пуста. После завершения темы здесь появится событие.
    </p>
    <ol class="history-list">
      <li v-for="event in data.items" :key="event.eventId">
        <strong>Тема завершена</strong>
        <p>{{ formatDate(event.occurredAt) }}</p>
        <p class="muted">Идентификатор темы: {{ event.topicId }}</p>
        <RouterLink :to="`/roadmaps/${event.roadmapId}`">Открыть роадмап</RouterLink>
      </li>
    </ol>
    <nav aria-label="Страницы истории" class="actions">
      <button :disabled="page === 1 || loading" @click="turnPage(-1)">Назад</button
      ><span>Страница {{ page }} · Всего {{ data.totalCount }}</span
      ><button
        :disabled="page * data.pageSize >= data.totalCount || page >= 10000 || loading"
        @click="turnPage(1)"
      >
        Далее
      </button>
    </nav>
  </section>
</template>
