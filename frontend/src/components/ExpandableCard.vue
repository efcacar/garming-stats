<script setup lang="ts">
import { t } from '../i18n'
import { onBeforeUnmount, ref, watch } from 'vue'

const props = withDefaults(defineProps<{ title: string; height?: number }>(), { height: 200 })
const expanded = ref(false)

function onKey(e: KeyboardEvent) { if (e.key === 'Escape') expanded.value = false }
watch(expanded, v => {
  if (v) window.addEventListener('keydown', onKey)
  else window.removeEventListener('keydown', onKey)
})
onBeforeUnmount(() => window.removeEventListener('keydown', onKey))
void props
</script>

<template>
  <div class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-5">
    <div class="flex items-center justify-between mb-4">
      <div class="text-xs text-slate-500 uppercase tracking-wider">{{ title }}</div>
      <div class="flex items-center gap-3">
        <slot name="legend" />
        <button :title="t('card.expand')" class="p-1 rounded text-slate-600 hover:text-slate-300 hover:bg-slate-700 transition-colors" @click="expanded = true">
          <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" class="w-3.5 h-3.5"><path d="M15 3h6v6M9 21H3v-6M21 3l-7 7M3 21l7-7" /></svg>
        </button>
      </div>
    </div>
    <slot :height="height" />
  </div>

  <Teleport to="body">
    <div v-if="expanded" class="fixed inset-0 z-50 bg-black/70 flex items-center justify-center p-6" @click="expanded = false">
      <div class="bg-slate-900 border border-slate-700 rounded-2xl p-6 w-full max-w-5xl shadow-2xl" @click.stop>
        <div class="flex items-center justify-between mb-5">
          <div class="text-sm font-medium text-slate-300 uppercase tracking-wider">{{ title }}</div>
          <div class="flex items-center gap-4">
            <slot name="legend" />
            <button class="p-1.5 rounded-lg text-slate-500 hover:text-slate-200 hover:bg-slate-800 transition-colors" :aria-label="t('common.close')" @click="expanded = false">
              <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" class="w-4 h-4"><path d="M18 6L6 18M6 6l12 12" /></svg>
            </button>
          </div>
        </div>
        <slot :height="480" />
      </div>
    </div>
  </Teleport>
</template>
