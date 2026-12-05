import { defineStore } from 'pinia'
import { ref } from 'vue'

export interface Toast { id: number; kind: 'ok' | 'error' | 'info'; text: string }

export const useToastStore = defineStore('toast', () => {
  const items = ref<Toast[]>([])
  let seq = 0

  function push(kind: Toast['kind'], text: string, ms = 4000) {
    const id = ++seq
    items.value = [...items.value, { id, kind, text }]
    setTimeout(() => dismiss(id), ms)
  }
  function dismiss(id: number) { items.value = items.value.filter(t => t.id !== id) }

  return { items, dismiss, ok: (t: string, ms?: number) => push('ok', t, ms), error: (t: string) => push('error', t, 6000), info: (t: string) => push('info', t) }
})
