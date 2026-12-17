<script setup lang="ts">
defineProps<{ loading: boolean; error: string }>()
defineEmits<{ retry: [] }>()
</script>

<template>
  <p v-if="loading" role="status" class="muted">Загружаем данные…</p>
  <div v-if="error" role="alert" class="notice error-notice">
    <p>{{ error }}</p>
    <button type="button" :disabled="loading" @click="$emit('retry')">Повторить</button>
  </div>
</template>
