<script setup lang="ts">
import { ref, watch } from 'vue'
import { useNotificationsApi } from '@/api/notifications'
import { useAsyncData } from '@/composables/useAsyncData'
import AsyncState from './AsyncState.vue'
const api = useNotificationsApi()
const { data, loading, error, reload } = useAsyncData(api.settings)
const enabled = ref(true)
const saving = ref(false)
const saveError = ref('')
const saved = ref(false)
watch(data, (value) => {
  if (value) enabled.value = value.deadlineRemindersEnabled
})
watch(enabled, () => {
  saved.value = false
})
async function save() {
  saving.value = true
  saveError.value = ''
  saved.value = false
  try {
    data.value = await api.updateSettings({ deadlineRemindersEnabled: enabled.value })
    saved.value = true
  } catch (cause) {
    saveError.value = cause instanceof Error ? cause.message : 'Не удалось сохранить настройки.'
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <section class="card">
    <h2>Уведомления</h2>
    <AsyncState :loading="loading" :error="error" @retry="reload" />
    <form v-if="data" @submit.prevent="save">
      <label class="notification-toggle" for="deadline-reminders"
        ><input
          id="deadline-reminders"
          v-model="enabled"
          type="checkbox"
          :disabled="saving || loading"
        />
        Напоминать о дедлайнах внутри сайта</label
      >
      <p class="muted">
        Напоминание появляется, когда до срока незавершённой задачи остаётся не больше
        {{ data.reminderHoursBeforeDeadline }} часов. Проверка выполняется раз в минуту. Уже
        просроченные задачи видны в списке задач.
      </p>
      <p class="muted">
        При отключении новые напоминания не создаются. Существующие остаются в списке.
      </p>
      <button class="primary" :disabled="saving || loading">
        {{ saving ? 'Сохраняем…' : 'Сохранить настройки' }}
      </button>
      <p v-if="saved" role="status">Настройки сохранены.</p>
      <p v-if="saveError" class="error-notice" role="alert">{{ saveError }}</p>
    </form>
    <RouterLink to="/notifications">Открыть уведомления</RouterLink>
  </section>
</template>

<style scoped>
.notification-toggle {
  display: flex;
  align-items: center;
  gap: 10px;
}
.notification-toggle input {
  width: auto;
  margin: 0;
}
</style>
