<script setup lang="ts">
import { t } from '../../i18n'
import { ref, watch } from 'vue'
import { api } from '../../api/http'
import Modal from '../Modal.vue'

const open = defineModel<boolean>({ required: true })
const emit = defineEmits<{ changed: [] }>()
const email = ref('')
const role = ref<'user' | 'admin'>('user')
const busy = ref(false)
const error = ref<string | null>(null)
const created = ref<{ email: string; link: string; isAdmin: boolean } | null>(null) // the link is shown once; only its hash is stored
const copied = ref(false)


async function create() {
  error.value = null
  created.value = null
  const v = email.value.trim()
  if (!(v.includes('@') ? /^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(v) : /^[A-Za-z0-9._-]{3,50}$/.test(v))) { error.value = t('invite.invalid'); return }
  busy.value = true
  try {
    const r = await api.post<{ email: string; token: string; isAdmin: boolean }>('/api/invitations', { email: email.value.trim(), isAdmin: role.value === 'admin' })
    created.value = { email: r.email, isAdmin: r.isAdmin, link: `${window.location.origin}/login?invite=${encodeURIComponent(r.token)}` }
    email.value = ''
    role.value = 'user'
    emit('changed')
  } catch (e) {
    error.value = (e as Error).message
  } finally {
    busy.value = false
  }
}

async function copy() {
  if (!created.value) return
  await navigator.clipboard.writeText(created.value.link)
  copied.value = true
  setTimeout(() => (copied.value = false), 2000)
}

watch(open, (o) => { if (!o) { created.value = null; error.value = null; email.value = ''; role.value = 'user' } })
</script>

<template>
  <Modal v-model="open" :title="t('invite.title')">
    <div class="space-y-4">
      <p class="text-sm text-slate-400">
        {{ t('invite.intro') }}
      </p>

      <form v-if="!created" class="space-y-3" @submit.prevent="create">
        <label class="block">
          <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('invite.id') }}</span>
          <input v-model="email" type="text" :placeholder="t('invite.idPh')" autocomplete="off" autocapitalize="none" spellcheck="false" class="field">
          <span class="block text-xs text-slate-500 mt-1">{{ t('invite.idHint') }}</span>
        </label>
        <label class="block">
          <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('invite.role') }}</span>
          <select v-model="role" class="field">
            <option value="user">{{ t('role.user') }}</option>
            <option value="admin">{{ t('role.admin') }}</option>
          </select>
        </label>
        <p v-if="error" role="alert" class="text-xs text-red-400">{{ error }}</p>
        <div class="flex justify-end gap-2">
          <button type="button" class="btn btn-ghost" @click="open = false">{{ t('common.cancel') }}</button>
          <button type="submit" :disabled="busy || !email" class="btn btn-primary">{{ busy ? t('invite.creating') : t('invite.create') }}</button>
        </div>
      </form>

      <div v-else class="space-y-3">
        <div class="px-3 py-2 rounded-lg text-xs border bg-amber-950/30 border-amber-800/40 text-amber-200">
          {{ t('invite.linkFor', { id: created.email, role: created.isAdmin ? t('invite.roleAdmin') : t('invite.roleUser') }) }}
        </div>
        <code class="block break-all bg-slate-950 border border-slate-700 rounded-lg px-3 py-2 text-xs text-slate-200">{{ created.link }}</code>
        <div class="flex justify-end gap-2">
          <button type="button" class="btn btn-ghost" @click="open = false">{{ t('common.close') }}</button>
          <button type="button" class="btn btn-primary" @click="copy">{{ copied ? t('invite.copied') : t('invite.copyLink') }}</button>
        </div>
      </div>
    </div>
  </Modal>
</template>
