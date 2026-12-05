<script setup lang="ts">
import { t, dateTag, serverMessage } from '../../i18n'
import { computed, ref } from 'vue'
import { api } from '../../api/http'
import { useActivityStore } from '../../stores/activity'
import { useToastStore } from '../../stores/toast'
import SettingsSection from './SettingsSection.vue'

const store = useActivityStore()
const toast = useToastStore()

const email = ref('')
const password = ref('')
const showPassword = ref(false)
const busy = ref(false)
const error = ref<string | null>(null)
const mfaSession = ref<string | null>(null)
const mfaCode = ref('')
const confirmingDisconnect = ref(false)
const deleteData = ref(false)

const g = computed(() => store.garmin)
const connected = computed(() => g.value?.connected === true)
const needsReauth = computed(() => g.value?.status === 'reauth_required')
const lastSync = computed(() => (g.value?.lastSyncAt ? new Date(g.value.lastSyncAt).toLocaleString(dateTag(), { dateStyle: 'medium', timeStyle: 'short' }) : null))

async function connect() {
  error.value = null
  busy.value = true
  try {
    const res = await api.post<{ status: string; sessionId?: string }>('/api/garmin/connect', { email: email.value.trim(), password: password.value })
    password.value = '' // never keep the password around
    if (res.status === 'mfa_required') { mfaSession.value = res.sessionId ?? null; return }
    await finishConnect()
  } catch (e) {
    error.value = (e as Error).message
  } finally {
    busy.value = false
  }
}

async function verifyMfa() {
  if (!mfaSession.value) return
  error.value = null
  busy.value = true
  try {
    await api.post('/api/garmin/mfa', { sessionId: mfaSession.value, code: mfaCode.value.trim() })
    await finishConnect()
  } catch (e) {
    error.value = (e as Error).message
    if (/caducado|expired|caducat/i.test(error.value)) mfaSession.value = null
  } finally {
    busy.value = false
  }
}

function cancelMfa() { mfaSession.value = null; mfaCode.value = ''; error.value = null }

async function finishConnect() {
  mfaSession.value = null; mfaCode.value = ''; email.value = ''
  await store.loadGarminStatus()
  toast.ok(t('garmin.connectedToast'))
  try { await store.startSync() } catch { /* shown in sidebar */ }
}

async function disconnect() {
  busy.value = true
  try {
    await api.del(`/api/garmin?deleteData=${deleteData.value}`)
    await store.loadAll()
    toast.info(t('garmin.disconnectedToast'))
    confirmingDisconnect.value = false
    deleteData.value = false
  } catch (e) {
    toast.error((e as Error).message)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <SettingsSection :title="t('garmin.title')">
    <div class="px-5 py-5 space-y-4">
      <!-- Connected -->
      <template v-if="connected">
        <div class="flex items-center gap-3 p-3 rounded-xl bg-slate-900/60 border border-slate-700/50">
          <div class="relative shrink-0 w-10 h-10 rounded-full bg-green-500/10 border border-green-500/30 flex items-center justify-center">
            <svg class="w-5 h-5 text-green-400" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 6L9 17l-5-5" /></svg>
          </div>
          <div class="min-w-0">
            <div class="text-sm font-medium text-slate-100 truncate">{{ g?.displayName || t('garmin.connected') }}</div>
            <div class="text-xs text-slate-500">{{ lastSync ? t('garmin.lastSync', { date: lastSync }) : t('garmin.neverSynced') }}</div>
          </div>
        </div>

        <div v-if="g?.lastError && !store.syncing" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ serverMessage(g.lastError) }}</div>

        <div v-if="!confirmingDisconnect" class="flex flex-wrap gap-2">
          <button type="button" class="btn btn-ghost relative overflow-hidden border border-primary/50 min-w-40" :disabled="store.syncing" @click="store.startSync().catch(() => {})">
            <span v-if="store.syncing || store.finishing" class="absolute inset-y-0 left-0 bg-primary transition-[width] duration-500 ease-out" :style="{ width: (store.progressPct ?? 0) + '%' }" aria-hidden="true" />
            <span class="relative" :class="(store.progressPct ?? 0) > 50 ? 'text-white' : ''">{{ store.syncing || store.finishing ? `${t('garmin.syncing')}${store.progressCounter ? ' ' + store.progressCounter : '…'}` : t('garmin.syncNow') }}</span>
          </button>
          <button type="button" class="btn btn-ghost" @click="confirmingDisconnect = true">{{ t('garmin.disconnect') }}</button>
        </div>

        <div v-else class="p-3 rounded-xl border border-red-800/40 bg-red-950/20 space-y-3">
          <p class="text-sm text-slate-300">{{ t('garmin.disconnectAsk') }}</p>
          <label class="flex items-center gap-2 text-xs text-slate-400 cursor-pointer select-none">
            <input v-model="deleteData" type="checkbox" class="accent-red-500 w-4 h-4"> {{ t('garmin.deleteData') }}
          </label>
          <div class="flex gap-2">
            <button type="button" class="btn btn-danger" :disabled="busy" @click="disconnect">{{ busy ? t('garmin.disconnecting') : t('garmin.disconnect') }}</button>
            <button type="button" class="btn btn-ghost" :disabled="busy" @click="confirmingDisconnect = false; deleteData = false">{{ t('common.cancel') }}</button>
          </div>
        </div>
      </template>

      <!-- Not connected -->
      <template v-else>
        <div v-if="needsReauth" class="px-3 py-2 rounded-lg text-xs border bg-amber-950/30 border-amber-800/40 text-amber-200">
          {{ t('garmin.reauth') }}
        </div>
        <p v-else class="text-sm text-slate-400">{{ t('garmin.connectIntro') }}</p>

        <form v-if="!mfaSession" class="space-y-4" autocomplete="off" novalidate @submit.prevent="connect">
          <label class="block">
            <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('garmin.email') }}</span>
            <input v-model="email" type="email" inputmode="email" autocomplete="off" autocapitalize="none" spellcheck="false" :placeholder="t('garmin.emailPh')" class="field">
          </label>
          <label class="block">
            <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('garmin.password') }}</span>
            <div class="relative">
              <input v-model="password" :type="showPassword ? 'text' : 'password'" autocomplete="off" :placeholder="t('garmin.passwordPh')" class="field pr-11">
              <button type="button" class="absolute inset-y-0 right-0 w-11 flex items-center justify-center text-slate-500 hover:text-slate-300" :aria-label="showPassword ? t('common.hide') : t('common.show')" @click="showPassword = !showPassword">
                <svg v-if="!showPassword" class="w-[18px] h-[18px]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8S1 12 1 12z" /><circle cx="12" cy="12" r="3" /></svg>
                <svg v-else class="w-[18px] h-[18px]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M17.94 17.94A10.07 10.07 0 0112 20c-7 0-11-8-11-8a18.45 18.45 0 015.06-5.94M9.9 4.24A9.12 9.12 0 0112 4c7 0 11 8 11 8a18.5 18.5 0 01-2.16 3.19M14.12 14.12a3 3 0 11-4.24-4.24M1 1l22 22" /></svg>
              </button>
            </div>
          </label>

          <div class="flex gap-2 text-xs text-slate-500 leading-relaxed">
            <svg class="w-4 h-4 shrink-0 mt-0.5 text-slate-500" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="3" y="11" width="18" height="11" rx="2" /><path d="M7 11V7a5 5 0 0110 0v4" /></svg>
            <span class="[&_strong]:text-slate-400" v-html="t('garmin.notStored')" />
          </div>

          <div v-if="error" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ error }}</div>

          <div class="flex items-center gap-3">
            <button type="submit" class="btn btn-primary" :disabled="busy || !email || !password">{{ busy ? t('garmin.connecting') : t('garmin.connect') }}</button>
            <span v-if="busy" class="text-xs text-slate-500">{{ t('garmin.loggingIn') }}</span>
          </div>
        </form>

        <form v-else class="space-y-4" novalidate @submit.prevent="verifyMfa">
          <div class="px-3 py-2 rounded-lg text-xs border bg-slate-900/60 border-slate-700/50 text-slate-300">
            {{ t('garmin.mfaSent') }}
          </div>
          <label class="block">
            <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('garmin.mfaCode') }}</span>
            <input v-model="mfaCode" type="text" inputmode="numeric" maxlength="12" autocomplete="one-time-code" placeholder="123456" class="field tracking-widest">
          </label>
          <div v-if="error" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ error }}</div>
          <div class="flex gap-2">
            <button type="submit" class="btn btn-primary" :disabled="busy || mfaCode.length < 4">{{ busy ? t('garmin.verifying') : t('garmin.verify') }}</button>
            <button type="button" class="btn btn-ghost" :disabled="busy" @click="cancelMfa">{{ t('common.cancel') }}</button>
          </div>
        </form>
      </template>
    </div>
  </SettingsSection>
</template>
