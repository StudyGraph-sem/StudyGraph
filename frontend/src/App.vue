<script setup lang="ts">
import { watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/auth'
import AppHeader from '@/components/AppHeader.vue'
const auth = useAuthStore()
const route = useRoute()
const router = useRouter()
watch(
  () => auth.authenticated,
  (authenticated) => {
    if (auth.initialized && !authenticated && route.meta.requiresAuth)
      void router.replace({
        path: '/login',
        query: { redirect: route.hash ? route.path : route.fullPath },
      })
  },
)
</script>

<template>
  <AppHeader />
  <main :class="{ 'auth-panel': route.meta.guestOnly }">
    <p v-if="!auth.initialized" role="status">Восстанавливаем сессию…</p>
    <RouterView />
  </main>
</template>
