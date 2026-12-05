<script setup lang="ts">
import { t } from '../../i18n'
import { ref, watch } from 'vue'
import { useToastStore } from '../../stores/toast'
import { api } from '../../api/http'
import Modal from '../Modal.vue'

const toast = useToastStore()
const open = ref(false)
const current = ref('')
const next = ref('')
const busy = ref(false)
const error = ref<string | null>(null)

watch(open, (o) => { if (!o) { current.value = ''; next.value = ''; error.value = null } })

async function submit() {
  error.value = null
  busy.value = true
  try {
    await api.post('/api/auth/change-password', { currentPassword: current.value, newPassword: next.value })
    open.value = false
    toast.ok(t('pw.done'))
  } catch (e) { error.value = (e as Error).message } finally { busy.value = false }
}
</script>

<template>
  <button type="button" class="btn btn-ghost shrink-0" @click="open = true">{{ t('pw.change') }}</button>

  <Modal v-model="open" :title="t('pw.change')">
    <form class="space-y-4" @submit.prevent="submit">
      <label class="block">
        <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('pw.current') }}</span>
        <input v-model="current" type="password" autocomplete="current-password" :placeholder="t('pw.currentPh')" class="field">
      </label>
      <label class="block">
        <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('pw.new') }}</span>
        <input v-model="next" type="password" autocomplete="new-password" :placeholder="t('pw.min8')" class="field">
      </label>
      <div v-if="error" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ error }}</div>
      <div class="flex justify-end gap-2">
        <button type="button" class="btn btn-ghost" @click="open = false">{{ t('common.cancel') }}</button>
        <button type="submit" class="btn btn-primary" :disabled="busy || !current || next.length < 8">{{ busy ? t('common.saving') : t('common.save') }}</button>
      </div>
    </form>
  </Modal>
</template>
