import { onMounted, onUnmounted, ref, shallowRef } from 'vue'

export function useAsyncData<T>(loader: () => Promise<T>) {
  const data = shallowRef<T | null>(null)
  const loading = ref(false)
  const error = ref('')
  let version = 0
  async function reload() {
    const requestVersion = ++version
    loading.value = true
    error.value = ''
    try {
      const result = await loader()
      if (requestVersion === version) data.value = result
    } catch (cause) {
      if (requestVersion === version)
        error.value = cause instanceof Error ? cause.message : 'Не удалось загрузить данные.'
    } finally {
      if (requestVersion === version) loading.value = false
    }
  }
  onMounted(reload)
  onUnmounted(() => {
    version++
  })
  return { data, loading, error, reload }
}
