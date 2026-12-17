<script setup lang="ts">
import { useAuthStore } from '@/stores/auth'
import NotificationBell from './NotificationBell.vue'
const auth = useAuthStore()
</script>

<template>
  <header class="app-header">
    <RouterLink class="brand" to="/">StudyGraph</RouterLink>
    <nav aria-label="Основная навигация">
      <template v-if="auth.authenticated">
        <RouterLink to="/subjects">Предметы</RouterLink>
        <RouterLink to="/dashboard">Обзор</RouterLink>
        <RouterLink to="/tasks">Задачи</RouterLink>
        <RouterLink to="/reports">Отчёт</RouterLink>
        <RouterLink to="/history">История</RouterLink>
        <NotificationBell />
        <RouterLink class="profile-link" to="/profile">Профиль</RouterLink>
      </template>
      <template v-else>
        <RouterLink to="/login">Вход</RouterLink>
        <RouterLink to="/register">Регистрация</RouterLink>
      </template>
    </nav>
  </header>
</template>

<style scoped>
nav:has(.profile-link) { flex: 1; }
.profile-link { margin-left: auto; }
</style>
