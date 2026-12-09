<script setup lang="ts">
import { ref, watch } from 'vue'
import { useGraphApi } from '@/api/graph'
import type { Topic } from '@/types/graph'

const props = defineProps<{ topic: Topic | null; subjectId: string }>()
const emit = defineEmits<{ close: [] }>()
const api = useGraphApi()
const messages = ref<{ role: 'user' | 'assistant'; content: string }[]>([])
const question = ref('')
const busy = ref(false)
const error = ref('')
let version = 0

watch(() => props.topic?.id, () => {
  version++
  messages.value = []
  question.value = ''
  error.value = ''
  busy.value = false
})

async function send() {
  const topic = props.topic
  const content = question.value.trim()
  if (!topic || !content || busy.value) return
  const currentVersion = version
  const outgoing = [...messages.value, { role: 'user' as const, content }].slice(-19)
  messages.value = outgoing
  question.value = ''
  busy.value = true
  error.value = ''
  try {
    const answer = await api.chat(topic.id, props.subjectId, outgoing)
    if (version === currentVersion) messages.value = [...messages.value, { role: 'assistant', content: answer.content }]
  } catch {
    if (version === currentVersion) {
      messages.value.pop()
      question.value = content
      error.value = 'Не удалось получить ответ. Проверь, что помощник запущен, и попробуй снова.'
    }
  } finally {
    if (version === currentVersion) busy.value = false
  }
}
</script>

<template>
  <div class="chat">
    <div class="chat-heading"><h2>Учебный помощник</h2><button type="button" class="close" aria-label="Закрыть чат" @click="emit('close')">×</button></div>
    <p v-if="!topic" class="hint">Выбери тему на графе, чтобы задать вопрос.</p>
    <template v-else>
      <p class="context">Тема: <strong>{{ topic.title }}</strong></p>
      <div class="messages" aria-live="polite">
        <p v-if="!messages.length" class="hint">Спроси о теме, попроси объяснение или пример.</p>
        <div v-for="(message, index) in messages" :key="index" class="message" :class="message.role"><strong>{{ message.role === 'user' ? 'Ты' : 'Помощник' }}</strong><p>{{ message.content }}</p></div>
        <p v-if="busy" class="hint" role="status">Помощник готовит ответ…</p>
      </div>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <form class="composer" @submit.prevent="send"><label for="chat-question">Твой вопрос</label><textarea id="chat-question" v-model="question" maxlength="4000" rows="3" :disabled="busy" placeholder="Например, объясни простыми словами" /><button class="send" type="submit" :disabled="busy || !question.trim()">Отправить</button></form>
    </template>
  </div>
</template>

<style scoped>
.chat{display:flex;flex-direction:column;height:100%;min-height:0;gap:14px}.chat-heading{display:flex;justify-content:space-between;align-items:center;gap:10px}.chat-heading h2{margin:0;font-size:16px}.close{border:0;background:none;font-size:24px;line-height:1;cursor:pointer;color:#555}.context,.hint,.error{font-size:13px;line-height:1.5;margin:0;color:#777}.context strong{color:#333}.messages{flex:1;min-height:120px;overflow:auto;display:flex;flex-direction:column;gap:12px}.message{border-radius:14px;padding:12px;background:#f2f4f3;font-size:13px;line-height:1.5;overflow-wrap:anywhere}.message.user{background:#e8f0f3}.message strong{font-size:12px}.message p{white-space:pre-wrap;margin:6px 0 0}.error{color:#a33b37}.composer{display:grid;gap:8px}.composer label{font-size:13px;font-weight:bold}.composer textarea{width:100%;font:inherit;font-size:13px;resize:vertical;border:1px solid #d5d5d2;border-radius:10px;padding:10px}.send{border:0;border-radius:999px;background:#242424;color:#fff;padding:11px 18px;font-weight:bold;cursor:pointer}.send:disabled{opacity:.5;cursor:default}
</style>
