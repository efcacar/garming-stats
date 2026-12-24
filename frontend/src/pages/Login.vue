<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useAuthStore } from '../stores/auth'
import { t, setLocale } from '../i18n'
import LanguageSelect from '../components/LanguageSelect.vue'

const auth = useAuthStore()
const route = useRoute()
const router = useRouter()

const mode = ref<'login' | 'register' | 'reset'>('login')
const resetToken = typeof route.query.reset === 'string' ? route.query.reset : ''
const email = ref('')
const password = ref('')
const displayName = ref('')
const busy = ref(false)
const error = ref<string | null>(null)
const showPassword = ref(false)

// Sign-up only exists for the very first account (bootstrap) or through an invitation link (?invite=...).
const inviteToken = typeof route.query.invite === 'string' ? route.query.invite : ''
const emailLocked = ref(false)
const notice = ref<string | null>(null)

onMounted(async () => {
  if (resetToken) {
    email.value = typeof route.query.user === 'string' ? route.query.user : ''
    mode.value = 'reset'
  } else if (inviteToken) {
    const invited = await auth.checkInvitation(inviteToken)
    if (invited) { email.value = invited; emailLocked.value = true; mode.value = 'register' }
    else notice.value = t('login.inviteInvalid')
  } else if (auth.bootstrap) {
    mode.value = 'register'
  }
})
const touched = ref({ email: false, password: false })
const EMAIL_RX = /^[^@\s]+@[^@\s]+\.[^@\s]+$/
// Email or username.
const idOk = (v: string) => (v.includes('@') ? EMAIL_RX.test(v) : /^[A-Za-z0-9._-]{3,50}$/.test(v))
const emailError = computed(() => (touched.value.email && !idOk(email.value.trim()) ? t('login.idInvalid') : null))
const passwordError = computed(() => (touched.value.password && (mode.value === 'register' || mode.value === 'reset') && password.value.length < 8 ? t('login.min8') : null))
const valid = computed(() => idOk(email.value.trim()) && (mode.value === 'login' ? password.value.length > 0 : password.value.length >= 8))

function go(m: 'login') {
  mode.value = m; error.value = null; notice.value = null; password.value = ''
  touched.value = { email: false, password: false }
  if (route.query.reset) router.replace({ name: 'login' })
}

async function submit() {
  touched.value = { email: true, password: true }
  if (!valid.value) return
  error.value = null
  busy.value = true
  try {
    if (mode.value === 'reset') {
      await auth.resetPassword(email.value.trim(), resetToken, password.value)
      password.value = ''
      mode.value = 'login'
      notice.value = t('login.resetDone')
      await router.replace({ name: 'login' })
      return
    }
    if (mode.value === 'login') await auth.login(email.value.trim(), password.value)
    else await auth.register(email.value.trim(), password.value, displayName.value.trim(), inviteToken)
    password.value = ''
    const redirect = typeof route.query.redirect === 'string' && route.query.redirect.startsWith('/') && !route.query.redirect.startsWith('//')
      ? route.query.redirect : '/'
    await router.replace(redirect)
  } catch (e) {
    error.value = (e as Error).message
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="min-h-dvh flex items-center justify-center p-4 pt-[calc(1rem+env(safe-area-inset-top))] pb-[calc(1rem+env(safe-area-inset-bottom))] bg-slate-950 relative">
    <div class="absolute top-4 right-4"><LanguageSelect compact @change="setLocale" /></div>
    <div class="w-full max-w-sm">
      <div class="text-center mb-6">
        <div class="mx-auto mb-3 w-12 h-12 rounded-2xl bg-primary/15 border border-primary/30 flex items-center justify-center">
          <svg class="w-6 h-6 text-primary" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 12h4l3-8 4 16 3-8h4" /></svg>
        </div>
        <h1 class="text-primary font-bold text-2xl tracking-tight">Garmin Stats</h1>
        <p class="text-sm text-slate-500 mt-1">{{ mode === 'login' ? t('login.subLogin') : mode === 'reset' ? t('login.subReset') : auth.bootstrap ? t('login.subBootstrap') : t('login.subInvited') }}</p>
      </div>

      <form class="bg-slate-900 border border-slate-700/50 rounded-2xl p-6 space-y-4 shadow-xl shadow-black/30" autocomplete="on" novalidate @submit.prevent="submit">
        <label v-if="mode === 'register'" class="block">
          <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('login.name') }} <span class="text-slate-600 font-normal">{{ t('login.optional') }}</span></span>
          <input v-model="displayName" type="text" maxlength="100" autocomplete="name" :placeholder="t('login.namePh')" class="field">
        </label>

        <label class="block">
          <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ t('login.idLabel') }}</span>
          <input v-model="email" type="text" :readonly="emailLocked || mode === 'reset'" autocomplete="username" inputmode="email" autocapitalize="none" spellcheck="false" :placeholder="t('login.idPh')" class="field" :class="{ 'field-error': emailError, 'opacity-70': emailLocked }" @blur="touched.email = true">
          <span v-if="emailError" class="block text-xs text-red-400 mt-1">{{ emailError }}</span>
        </label>

        <label class="block">
          <span class="block text-xs font-medium text-slate-400 mb-1.5">{{ mode === 'reset' ? t('login.newPassword') : t('login.password') }}</span>
          <div class="relative">
            <input v-model="password" :type="showPassword ? 'text' : 'password'" :autocomplete="mode === 'login' ? 'current-password' : 'new-password'" :placeholder="mode === 'login' ? t('login.passwordPh') : t('login.min8')" class="field pr-11" :class="{ 'field-error': passwordError }" @blur="touched.password = true">
            <button type="button" class="absolute inset-y-0 right-0 w-11 flex items-center justify-center text-slate-500 hover:text-slate-300" :aria-label="showPassword ? t('common.hide') : t('common.show')" @click="showPassword = !showPassword">
              <svg v-if="!showPassword" class="w-[18px] h-[18px]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8S1 12 1 12z" /><circle cx="12" cy="12" r="3" /></svg>
              <svg v-else class="w-[18px] h-[18px]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M17.94 17.94A10.07 10.07 0 0112 20c-7 0-11-8-11-8a18.45 18.45 0 015.06-5.94M9.9 4.24A9.12 9.12 0 0112 4c7 0 11 8 11 8a18.5 18.5 0 01-2.16 3.19M14.12 14.12a3 3 0 11-4.24-4.24M1 1l22 22" /></svg>
            </button>
          </div>
          <span v-if="passwordError" class="block text-xs text-red-400 mt-1">{{ passwordError }}</span>
          <span v-else-if="mode === 'register' || mode === 'reset'" class="block text-xs text-slate-500 mt-1">{{ t('login.passphraseHint') }}</span>
        </label>

        <div v-if="notice" role="status" class="px-3 py-2 rounded-lg text-xs border bg-amber-950/40 border-amber-800/50 text-amber-300">{{ notice }}</div>
        <div v-if="error" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ error }}</div>

        <button type="submit" :disabled="busy" class="w-full h-10 rounded-lg bg-primary text-white text-sm font-medium hover:brightness-110 active:brightness-95 disabled:opacity-60 disabled:cursor-not-allowed transition">
          {{ busy ? t('login.wait') : mode === 'login' ? t('login.enter') : mode === 'reset' ? t('login.savePassword') : t('login.createAccount') }}
        </button>
        <button v-if="mode === 'reset'" type="button" class="block mx-auto text-xs text-slate-400 hover:text-slate-200 hover:underline" @click="go('login')">{{ t('login.back') }}</button>
      </form>

      <p class="text-xs text-slate-600 text-center mt-4">{{ mode === 'login' ? t('login.inviteOnly') : '' }}</p>
    </div>
  </div>
</template>

