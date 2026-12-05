<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useAuthStore } from '../stores/auth'

const auth = useAuthStore()
const route = useRoute()
const router = useRouter()

const mode = ref<'login' | 'register'>('login')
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
  if (inviteToken) {
    const invited = await auth.checkInvitation(inviteToken)
    if (invited) { email.value = invited; emailLocked.value = true; mode.value = 'register' }
    else notice.value = 'Esta invitación no es válida o ha caducado. Pide una nueva a quien te invitó.'
  } else if (auth.bootstrap) {
    mode.value = 'register'
  }
})
const touched = ref({ email: false, password: false })
const emailError = computed(() => (touched.value.email && !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email.value.trim()) ? 'Introduce un email válido' : null))
const passwordError = computed(() => (touched.value.password && mode.value === 'register' && password.value.length < 12 ? 'Mínimo 12 caracteres' : null))
const valid = computed(() => /^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email.value.trim()) && (mode.value === 'login' ? password.value.length > 0 : password.value.length >= 12))


async function submit() {
  touched.value = { email: true, password: true }
  if (!valid.value) return
  error.value = null
  busy.value = true
  try {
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
  <div class="min-h-screen flex items-center justify-center p-4 bg-slate-950">
    <div class="w-full max-w-sm">
      <div class="text-center mb-6">
        <div class="mx-auto mb-3 w-12 h-12 rounded-2xl bg-primary/15 border border-primary/30 flex items-center justify-center">
          <svg class="w-6 h-6 text-primary" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 12h4l3-8 4 16 3-8h4" /></svg>
        </div>
        <h1 class="text-primary font-bold text-2xl tracking-tight">Garmin Stats</h1>
        <p class="text-sm text-slate-500 mt-1">{{ mode === 'login' ? 'Inicia sesión para ver tus entrenamientos' : auth.bootstrap ? 'Crea la cuenta de administrador' : 'Te han invitado: crea tu cuenta' }}</p>
      </div>

      <form class="bg-slate-900 border border-slate-700/50 rounded-2xl p-6 space-y-4 shadow-xl shadow-black/30" autocomplete="on" novalidate @submit.prevent="submit">
        <label v-if="mode === 'register'" class="block">
          <span class="block text-xs font-medium text-slate-400 mb-1.5">Nombre <span class="text-slate-600 font-normal">(opcional)</span></span>
          <input v-model="displayName" type="text" maxlength="100" autocomplete="name" placeholder="Cómo quieres que te llamemos" class="field">
        </label>

        <label class="block">
          <span class="block text-xs font-medium text-slate-400 mb-1.5">Email</span>
          <input v-model="email" type="email" :readonly="emailLocked" autocomplete="username" inputmode="email" autocapitalize="none" spellcheck="false" placeholder="tu@email.com" class="field" :class="{ 'field-error': emailError, 'opacity-70': emailLocked }" @blur="touched.email = true">
          <span v-if="emailError" class="block text-xs text-red-400 mt-1">{{ emailError }}</span>
        </label>

        <label class="block">
          <span class="block text-xs font-medium text-slate-400 mb-1.5">Contraseña</span>
          <div class="relative">
            <input v-model="password" :type="showPassword ? 'text' : 'password'" :autocomplete="mode === 'login' ? 'current-password' : 'new-password'" :placeholder="mode === 'login' ? 'Tu contraseña' : 'Mínimo 12 caracteres'" class="field pr-11" :class="{ 'field-error': passwordError }" @blur="touched.password = true">
            <button type="button" class="absolute inset-y-0 right-0 w-11 flex items-center justify-center text-slate-500 hover:text-slate-300" :aria-label="showPassword ? 'Ocultar contraseña' : 'Mostrar contraseña'" @click="showPassword = !showPassword">
              <svg v-if="!showPassword" class="w-[18px] h-[18px]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8S1 12 1 12z" /><circle cx="12" cy="12" r="3" /></svg>
              <svg v-else class="w-[18px] h-[18px]" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M17.94 17.94A10.07 10.07 0 0112 20c-7 0-11-8-11-8a18.45 18.45 0 015.06-5.94M9.9 4.24A9.12 9.12 0 0112 4c7 0 11 8 11 8a18.5 18.5 0 01-2.16 3.19M14.12 14.12a3 3 0 11-4.24-4.24M1 1l22 22" /></svg>
            </button>
          </div>
          <span v-if="passwordError" class="block text-xs text-red-400 mt-1">{{ passwordError }}</span>
          <span v-else-if="mode === 'register'" class="block text-xs text-slate-500 mt-1">Una frase larga es mejor que símbolos sueltos.</span>
        </label>

        <div v-if="notice" role="status" class="px-3 py-2 rounded-lg text-xs border bg-amber-950/40 border-amber-800/50 text-amber-300">{{ notice }}</div>
        <div v-if="error" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ error }}</div>

        <button type="submit" :disabled="busy" class="w-full h-10 rounded-lg bg-primary text-white text-sm font-medium hover:brightness-110 active:brightness-95 disabled:opacity-60 disabled:cursor-not-allowed transition">
          {{ busy ? 'Un momento…' : mode === 'login' ? 'Entrar' : 'Crear cuenta' }}
        </button>
      </form>

      <p class="text-xs text-slate-600 text-center mt-4">{{ mode === 'login' ? 'El acceso es solo por invitación.' : '' }}</p>
    </div>
  </div>
</template>

<style scoped>
.field {
  width: 100%;
  height: 2.5rem;
  padding: 0 0.75rem;
  border-radius: 0.5rem;
  background: rgb(15 23 42 / 0.8);
  border: 1px solid rgb(51 65 85 / 0.8);
  color: rgb(226 232 240);
  font-size: 0.875rem;
  outline: none;
  transition: border-color 0.15s, box-shadow 0.15s;
}
.field::placeholder { color: rgb(100 116 139 / 0.7); }
.field:focus { border-color: var(--color-primary); box-shadow: 0 0 0 3px color-mix(in srgb, var(--color-primary) 25%, transparent); }
.field-error { border-color: rgb(239 68 68 / 0.7); }
.field:-webkit-autofill { -webkit-text-fill-color: rgb(226 232 240); box-shadow: 0 0 0 1000px rgb(15 23 42) inset; }
</style>
