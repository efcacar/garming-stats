<script setup lang="ts">
import { t } from '../i18n'
import { useToastStore } from '../stores/toast'
const toasts = useToastStore()
const COLORS = { ok: 'border-green-700/60 text-green-200', error: 'border-red-700/60 text-red-200', info: 'border-slate-600 text-slate-200' } as const
</script>

<template>
  <div class="fixed top-4 right-4 z-[100] flex flex-col gap-2 w-80 max-w-[calc(100vw-2rem)] pointer-events-none" aria-live="polite">
    <div v-for="item in toasts.items" :key="item.id" role="status" class="pointer-events-auto flex items-start gap-3 px-4 py-3 rounded-xl border bg-slate-900 shadow-xl shadow-black/40 text-sm" :class="COLORS[item.kind]">
      <span class="flex-1 min-w-0 break-words">{{ item.text }}</span>
      <button type="button" class="text-slate-500 hover:text-slate-200 leading-none text-lg" :aria-label="t('common.close')" @click="toasts.dismiss(item.id)">×</button>
    </div>
  </div>
</template>
