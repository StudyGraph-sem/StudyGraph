import { ref } from 'vue'
import { defineStore } from 'pinia'
import { useAuthStore } from './auth'
import { useNotificationsApi } from '@/api/notifications'

export const useNotificationsStore = defineStore('notifications', () => {
  const unreadCount = ref<number | null>(null)
  const auth = useAuthStore()
  const api = useNotificationsApi()
  let version = 0

  function reset() {
    version++
    unreadCount.value = null
  }
  async function refresh() {
    if (!auth.authenticated) {
      reset()
      return
    }
    const userId = auth.user?.id
    const requestVersion = ++version
    try {
      const result = await api.unreadCount()
      if (requestVersion === version && auth.user?.id === userId && auth.authenticated)
        unreadCount.value = result.unreadCount
    } catch {
      if (requestVersion === version) unreadCount.value = null
    }
  }
  return { unreadCount, refresh, reset }
})
