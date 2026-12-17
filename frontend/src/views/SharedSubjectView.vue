<script setup lang="ts">
import { ref, watch } from 'vue'
import { useRoute } from 'vue-router'
import { ApiError } from '@/api/http'
import { useSubjectsApi } from '@/api/subjects'
import type { RoadmapSummary, Subject } from '@/types/subjects'

const route = useRoute()
const api = useSubjectsApi()
const subject = ref<Subject | null>(null)
const roadmaps = ref<RoadmapSummary[]>([])
const loading = ref(true)
const error = ref('')
let version = 0

async function load() {
  const current = ++version
  const id = String(route.params.subjectId ?? '')
  loading.value = true
  error.value = ''
  subject.value = null
  roadmaps.value = []
  try {
    const [item, list] = await Promise.all([api.get(id), api.roadmaps(id)])
    if (current !== version) return
    subject.value = item
    roadmaps.value = list
  } catch (cause) {
    if (current !== version) return
    error.value = cause instanceof ApiError && (cause.status === 403 || cause.status === 404)
      ? 'Предмет не найден или ссылка больше не даёт к нему доступа.'
      : 'Не удалось загрузить предмет. Попробуй ещё раз.'
  } finally {
    if (current === version) loading.value = false
  }
}
watch(() => route.params.subjectId, load, { immediate: true })
</script>

<template>
  <div class="shared-page">
    <RouterLink class="back" to="/subjects">← Предметы</RouterLink>
    <p v-if="loading" role="status">Загружаем предмет…</p>
    <div v-else-if="error" class="card" role="alert"><p>{{ error }}</p><button @click="load">Попробовать снова</button></div>
    <template v-else-if="subject">
      <h1>{{ subject.title }}</h1>
      <p v-if="subject.description" class="description">{{ subject.description }}</p>
      <section class="card">
        <h2>Роадмапы</h2>
        <p v-if="!roadmaps.length" class="description">Роадмапов пока нет.</p>
        <ul v-else><li v-for="roadmap in roadmaps" :key="roadmap.id"><div><strong>{{ roadmap.title }}</strong><p v-if="roadmap.description" class="description">{{ roadmap.description }}</p></div><RouterLink :to="{ path: `/roadmaps/${roadmap.id}`, query: { subject: subject.id } }">Открыть граф →</RouterLink></li></ul>
      </section>
    </template>
  </div>
</template>

<style>
body:has(.shared-page){margin:0;background:#f7f7f6;color:#202020;font-family:'Trebuchet MS',Arial,sans-serif}
body:has(.shared-page)>#app>header{height:74px;box-sizing:border-box;padding:0 5%;display:flex;align-items:center;gap:55px;background:#fff;border-bottom:1px solid #e8e8e7}
body:has(.shared-page)>#app>header nav{display:flex;gap:30px}
body:has(.shared-page)>#app>header nav a{text-decoration:none;color:#777;font-size:14px}
main:has(.shared-page){max-width:none}
@media(min-width:1001px) and (min-height:600px){body:has(.shared-page){overflow:hidden}main:has(.shared-page){height:calc(100dvh - 74px);overflow:hidden}}
</style>
<style scoped>
.shared-page{max-width:1100px;margin:auto;padding:35px 5% 50px;box-sizing:border-box}.back{color:#777;font-size:13px;text-decoration:none}.shared-page h1{font-size:clamp(30px,4vw,42px);letter-spacing:-1px;margin:26px 0 10px}.description{color:#777;font-size:14px;line-height:1.5;overflow-wrap:anywhere}.card{background:white;border:1px solid #e8e8e6;border-radius:24px;padding:26px;margin-top:30px}.card h2{font-size:18px;margin:0 0 20px}.card ul{list-style:none;padding:0;margin:0;display:grid;gap:10px}.card li{background:#f3f3f1;border-radius:15px;padding:18px;display:flex;justify-content:space-between;align-items:center;gap:16px}.card li strong{overflow-wrap:anywhere}.card li p{margin:8px 0 0}.card a,.card button{color:#222;font-weight:bold;font-size:13px}.card button{background:white;border:1px solid #ccc;border-radius:20px;padding:10px 16px}.card a{white-space:nowrap}@media(max-width:600px){.card li{align-items:flex-start;flex-direction:column}}
@media(min-width:1001px) and (min-height:600px){.shared-page{height:100%;display:flex;flex-direction:column;padding-bottom:24px}.back,.shared-page h1,.shared-page>p{flex-shrink:0}.shared-page>.card{min-height:0;overflow:auto}}
</style>
