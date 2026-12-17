<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useLearningApi } from '@/api/learning'
import { useAsyncData } from '@/composables/useAsyncData'
import { downloadPdf } from '@/features/planning/format'
import AsyncState from '@/components/AsyncState.vue'
import ReportDocument from '@/components/ReportDocument.vue'
const api = useLearningApi()
const route = useRoute()
const router = useRouter()
const roadmapId = computed({
  get: () => (typeof route.query.roadmapId === 'string' ? route.query.roadmapId.toLowerCase() : ''),
  set: (value: string) => {
    void router.replace({ path: '/reports', query: value ? { roadmapId: value } : {} })
  },
})
const scopes = useAsyncData(api.statistics)
const roadmaps = computed(() => scopes.data.value?.learning.roadmaps ?? [])
const knownScope = computed(
  () => !roadmapId.value || roadmaps.value.some((item) => item.id === roadmapId.value),
)
const { data, loading, error, reload } = useAsyncData(() =>
  api.report(roadmapId.value || undefined),
)
const current = computed(
  () => data.value !== null && (data.value.roadmapId ?? '') === roadmapId.value,
)
const downloading = ref(false)
const downloadError = ref('')
watch(roadmapId, () => {
  data.value = null
  downloadError.value = ''
  void reload()
})
async function pdf() {
  if (!current.value || loading.value || downloading.value) return
  const selectedId = data.value?.roadmapId ?? undefined
  downloading.value = true
  downloadError.value = ''
  try {
    downloadPdf(await api.pdf(selectedId), selectedId)
  } catch (cause) {
    downloadError.value = cause instanceof Error ? cause.message : 'Не удалось скачать PDF.'
  } finally {
    downloading.value = false
  }
}
function printReport() {
  if (current.value && !loading.value) window.print()
}
</script>

<template>
  <section class="page-heading no-print">
    <div>
      <h1>Мой отчёт</h1>
      <p class="muted">Прогресс, задачи и дедлайны на дату формирования.</p>
    </div>
    <div class="actions">
      <button :disabled="!current || downloading || loading" class="primary" @click="pdf">
        {{ downloading ? 'Готовим PDF…' : 'Скачать PDF' }}</button
      ><button :disabled="!current || loading" @click="printReport">Печать</button
      ><button :disabled="loading" @click="reload">Обновить</button>
    </div>
  </section>
  <section class="card no-print" aria-label="Выбор роадмапа для отчёта">
    <div class="report-scope">
      <label for="report-roadmap">Роадмап</label>
      <select id="report-roadmap" v-model="roadmapId" :disabled="scopes.loading.value || downloading">
        <option value="">Все мои роадмапы</option>
        <option v-if="!knownScope" :value="roadmapId">Выбранный роадмап</option>
        <option v-for="roadmap in roadmaps" :key="roadmap.id" :value="roadmap.id">
          {{ roadmap.title }}
        </option>
      </select>
    </div>
    <p class="muted">
      Диаграммы, PDF и печать используют выбранный роадмап. Задачи показаны отдельно для всего
      аккаунта.
    </p>
    <AsyncState
      :loading="scopes.loading.value"
      :error="scopes.error.value"
      @retry="scopes.reload"
    />
    <p v-if="!scopes.loading.value && !scopes.error.value && !roadmaps.length" class="muted">
      Личных роадмапов пока нет. Создайте роадмап или скопируйте его из предметов.
    </p>
  </section>
  <AsyncState :loading="loading" :error="error" @retry="reload" />
  <p v-if="downloadError" class="notice error-notice no-print" role="alert">{{ downloadError }}</p>
  <ReportDocument v-if="data && current" :report="data" />
</template>

<style scoped>
.report-scope{display:flex;align-items:center;gap:12px;flex-wrap:wrap}
</style>
