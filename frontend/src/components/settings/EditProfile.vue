<script setup lang="ts">
import { t } from '../../i18n'
import { computed, ref, watch } from 'vue'
import { useAuthStore } from '../../stores/auth'
import { useToastStore } from '../../stores/toast'
import Modal from '../Modal.vue'

const auth = useAuthStore()
const toast = useToastStore()
const open = ref(false)
const name = ref('')
const userName = ref('')
const email = ref('')
const password = ref('')
const busy = ref(false)
const error = ref<string | null>(null)

watch(open, (o) => {
  if (!o) return
  name.value = auth.user?.displayName ?? ''
  userName.value = auth.user?.userName ?? ''
  email.value = auth.user?.emailAddress ?? ''
  password.value = ''
  error.value = null
})

// Changing how you sign in (username/email) asks for the current password.
const sensitive = computed(() => userName.value.trim() !== (auth.user?.userName ?? '') || email.value.trim().toLowerCase() !== (auth.user?.emailAddress ?? '').toLowerCase())

async function submit() {
  busy.value = true
  error.value = null
  try {
    await auth.updateProfile({
      displayName: name.value.trim(),
      userName: userName.value.trim(),
      email: email.value.trim(),
      currentPassword: sensitive.value ? password.value : undefined,
    })
    open.value = false
    toast.ok(t('profile.saved'))
  } catch (e) { error.value = (e as Error).message } finally { busy.value = false }
}
</script>

<template>
  <button type="button" class="shrink-0 p-1 rounded-md text-slate-500 hover:text-slate-200 hover:bg-slate-700/60" :title="t('profile.edit')" :aria-label="t('profile.edit')" @click="open = true">
    <svg class="w-3.5 h-3.5" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 20h9M16.5 3.5a2.1 2.1 0 013 3L7 19l-4 1 1-4 12.5-12.5z" /></svg>
  </button>

  <Modal v-model="open" :title="t('profile.edit')">
    <form class="space-y-4" @submit.prevent="submit">
      <label class="block">
        <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('profile.name') }}</span>
        <input v-model="name" type="text" maxlength="100" autocomplete="name" :placeholder="t('profile.namePh')" class="field">
      </label>
      <label class="block">
        <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('profile.userName') }}</span>
        <input v-model="userName" type="text" maxlength="254" autocomplete="username" autocapitalize="none" spellcheck="false" class="field">
        <span class="block text-xs text-slate-500 mt-1">{{ t('profile.userNameHint') }}</span>
      </label>
      <label class="block">
        <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('profile.email') }} <span class="text-slate-600 font-normal">{{ t('login.optional') }}</span></span>
        <input v-model="email" type="email" maxlength="254" autocomplete="email" autocapitalize="none" spellcheck="false" :placeholder="t('profile.emailPh')" class="field">
        <span class="block text-xs text-slate-500 mt-1">{{ t('profile.emailHint') }}</span>
      </label>
      <label v-if="sensitive" class="block">
        <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('pw.current') }}</span>
        <input v-model="password" type="password" autocomplete="current-password" :placeholder="t('profile.confirmPh')" class="field">
      </label>
      <div v-if="error" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ error }}</div>
      <div class="flex justify-end gap-2">
        <button type="button" class="btn btn-ghost" @click="open = false">{{ t('common.cancel') }}</button>
        <button type="submit" class="btn btn-primary" :disabled="busy || !userName.trim() || (sensitive && !password)">{{ busy ? t('common.saving') : t('common.save') }}</button>
      </div>
    </form>
  </Modal>
</template>
