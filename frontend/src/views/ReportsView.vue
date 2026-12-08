<script setup lang="ts">
import { ref } from 'vue'
import { useLearningApi } from '@/api/learning'
import { useAsyncData } from '@/composables/useAsyncData'
import { downloadPdf } from '@/features/planning/format'
import AsyncState from '@/components/AsyncState.vue'
import ReportDocument from '@/components/ReportDocument.vue'
const api = useLearningApi()
const { data, loading, error, reload } = useAsyncData(api.report)
const downloading = ref(false)
const downloadError = ref('')
async function pdf() {
  downloading.value = true
  downloadError.value = ''
  try {
    downloadPdf(await api.pdf())
  } catch (cause) {
    downloadError.value = cause instanceof Error ? cause.message : 'Не удалось скачать PDF.'
  } finally {
    downloading.value = false
  }
}
function printReport() {
  window.print()
}
</script>

<template>
  <section class="page-heading no-print">
    <div>
      <h1>Мой отчёт</h1>
      <p class="muted">Прогресс, задачи и дедлайны на дату формирования.</p>
    </div>
    <div class="actions">
      <button :disabled="!data || downloading || loading" class="primary" @click="pdf">
        {{ downloading ? 'Готовим PDF…' : 'Скачать PDF' }}</button
      ><button :disabled="!data || loading" @click="printReport">Печать</button
      ><button :disabled="loading" @click="reload">Обновить</button>
    </div>
  </section>
  <AsyncState :loading="loading" :error="error" @retry="reload" />
  <p v-if="downloadError" class="notice error-notice no-print" role="alert">{{ downloadError }}</p>
  <ReportDocument v-if="data" :report="data" />
</template>
