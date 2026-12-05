<script setup lang="ts">
import { t } from '../i18n'
import { onErrorCaptured, ref } from 'vue'

const error = ref<Error | null>(null)
onErrorCaptured(e => {
  error.value = e instanceof Error ? e : new Error(String(e))
  return false
})
</script>

<template>
  <div v-if="error" role="alert" class="p-6 m-6 rounded-xl border border-red-800/50 bg-red-950/40 text-red-300">
    <div class="font-semibold mb-1">{{ t('err.page') }}</div>
    <div class="text-xs opacity-80 mb-3">{{ error.message }}</div>
    <button class="px-3 py-1.5 rounded-lg bg-slate-800 text-slate-200 text-sm" @click="error = null">{{ t('common.retry') }}</button>
  </div>
  <slot v-else />
</template>
