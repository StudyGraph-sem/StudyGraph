<script setup lang="ts">
import { ref } from 'vue'
import { useNotificationsApi } from '@/api/notifications'
import { useNotificationsStore } from '@/stores/notifications'
import { useAsyncData } from '@/composables/useAsyncData'
import { formatDate } from '@/features/planning/format'
import AsyncState from '@/components/AsyncState.vue'
const api = useNotificationsApi()
const notifications = useNotificationsStore()
const page = ref(1)
const busyId = ref('')
const actionError = ref('')
const { data, loading, error, reload } = useAsyncData(() => api.list(page.value))
async function markRead(id: string) {
  busyId.value = id
  actionError.value = ''
  try {
    await api.markRead(id)
    await Promise.all([reload(), notifications.refresh()])
  } catch (cause) {
    actionError.value = cause instanceof Error ? cause.message : 'Не удалось отметить уведомление.'
  } finally {
    busyId.value = ''
  }
}
function turnPage(offset: number) {
  page.value += offset
  void reload()
}
</script>

<template>
  <section class="page-heading">
    <div>
      <h1>Уведомления</h1>
      <p class="muted">Напоминания о ближайших сроках ваших задач.</p>
    </div>
    <div class="actions">
      <RouterLink class="button" to="/profile">Настройки</RouterLink
      ><button :disabled="loading" @click="reload">Обновить</button>
    </div>
  </section>
  <AsyncState :loading="loading" :error="error" @retry="reload" />
  <p v-if="actionError" role="alert" class="notice error-notice">{{ actionError }}</p>
  <section v-if="data" class="card">
    <p v-if="!data.items.length" class="muted">
      Напоминаний пока нет. Они появятся, когда до срока задачи останется не больше суток.
    </p>
    <p v-else class="muted">Непрочитанных: {{ data.unreadCount }}</p>
    <ol class="history-list">
      <li v-for="item in data.items" :key="item.id">
        <strong>{{ item.taskTitle }}</strong>
        <p>Дедлайн: {{ formatDate(item.dueAt) }}</p>
        <p class="muted">Напоминание создано {{ formatDate(item.createdAt) }}</p>
        <div class="actions">
          <RouterLink to="/tasks">К задачам</RouterLink
          ><button v-if="!item.readAt" :disabled="!!busyId || loading" @click="markRead(item.id)">
            {{ busyId === item.id ? 'Сохраняем…' : 'Отметить прочитанным' }}</button
          ><span v-else class="muted">Прочитано</span>
        </div>
      </li>
    </ol>
    <nav v-if="data.totalCount" class="actions" aria-label="Страницы уведомлений">
      <button :disabled="page === 1 || loading || !!busyId" @click="turnPage(-1)">Назад</button>
      <span>Страница {{ page }} · Всего {{ data.totalCount }}</span>
      <button
        :disabled="page * data.pageSize >= data.totalCount || page >= 10000 || loading || !!busyId"
        @click="turnPage(1)"
      >
        Далее
      </button>
    </nav>
  </section>
</template>
