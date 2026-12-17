<script setup lang="ts">
import { onMounted, onUnmounted, watch } from 'vue'
import { useAuthStore } from '@/stores/auth'
import { useNotificationsStore } from '@/stores/notifications'
const notifications = useNotificationsStore()
const auth = useAuthStore()
watch(
  () => auth.user?.id,
  () => {
    notifications.reset()
    void notifications.refresh()
  },
  { immediate: true },
)
let timer: ReturnType<typeof setInterval>
onMounted(() => {
  timer = setInterval(() => {
    void notifications.refresh()
  }, 30000)
})
onUnmounted(() => {
  clearInterval(timer)
  notifications.reset()
})
</script>

<template>
  <RouterLink
    to="/notifications"
    :aria-label="
      notifications.unreadCount
        ? `Уведомления: ${notifications.unreadCount} непрочитанных`
        : 'Уведомления'
    "
  >
    Уведомления
    <span v-if="notifications.unreadCount" class="notification-badge">{{
      notifications.unreadCount > 99 ? '99+' : notifications.unreadCount
    }}</span>
  </RouterLink>
</template>

<style scoped>
.notification-badge {
  display: inline-block;
  padding: 1px 6px;
  border-radius: 12px;
  background: #222;
  color: white;
  font-size: 11px;
}
</style>
