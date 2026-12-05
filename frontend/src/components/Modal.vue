<script setup lang="ts">
import { t } from '../i18n'
import { ref, watch, nextTick } from 'vue'

const props = defineProps<{ modelValue: boolean; title: string }>()
const emit = defineEmits<{ 'update:modelValue': [value: boolean] }>()
const dlg = ref<HTMLDialogElement | null>(null)

// Native <dialog>: focus trap, Esc to close and inert background come for free.
watch(() => props.modelValue, async (open) => {
  await nextTick()
  if (open && !dlg.value?.open) dlg.value?.showModal()
  else if (!open && dlg.value?.open) dlg.value.close()
}, { immediate: true, flush: 'post' })

function onClick(e: MouseEvent) { if (e.target === dlg.value) emit('update:modelValue', false) } // backdrop click
</script>

<template>
  <dialog ref="dlg" class="m-auto w-[min(26rem,calc(100vw-2rem))] p-0 rounded-2xl bg-slate-900 text-slate-200 border border-slate-700/50 shadow-2xl shadow-black/50 backdrop:bg-black/60" @click="onClick" @close="emit('update:modelValue', false)" @cancel.prevent="emit('update:modelValue', false)">
    <div v-if="modelValue" class="p-6">
      <div class="flex items-start justify-between gap-4 mb-4">
        <h2 class="text-base font-semibold text-slate-100">{{ title }}</h2>
        <button type="button" class="-mt-1 -mr-2 p-1.5 rounded-lg text-slate-500 hover:text-slate-200 hover:bg-slate-800" :aria-label="t('common.close')" @click="emit('update:modelValue', false)">
          <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M6 6l12 12M18 6L6 18" /></svg>
        </button>
      </div>
      <slot />
    </div>
  </dialog>
</template>
