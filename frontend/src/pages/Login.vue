<script setup lang="ts">
import { computed, ref } from 'vue'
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

const canRegister = computed(() => auth.registrationOpen)
const rules = {
  email: (v: string) => /.+@.+\..+/.test(v) || 'Introduce un email válido',
  password: (v: string) => mode.value === 'login' || v.length >= 12 || 'Mínimo 12 caracteres',
}

async function submit() {
  error.value = null
  busy.value = true
  try {
    if (mode.value === 'login') await auth.login(email.value.trim(), password.value)
    else await auth.register(email.value.trim(), password.value, displayName.value.trim())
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
    <form class="w-full max-w-sm bg-slate-900 border border-slate-700/50 rounded-2xl p-6 space-y-4" autocomplete="on" @submit.prevent="submit">
      <div>
        <div class="text-primary font-bold text-2xl tracking-tight">Garmin Stats</div>
        <p class="text-sm text-slate-500 mt-1">{{ mode === 'login' ? 'Inicia sesión para ver tus entrenamientos' : 'Crea tu cuenta' }}</p>
      </div>

      <q-input v-model="email" dark filled dense type="email" label="Email" autocomplete="username" :rules="[rules.email]" lazy-rules />
      <q-input v-if="mode === 'register'" v-model="displayName" dark filled dense label="Nombre (opcional)" autocomplete="name" maxlength="100" />
      <q-input
        v-model="password" dark filled dense label="Contraseña" :type="showPassword ? 'text' : 'password'"
        :autocomplete="mode === 'login' ? 'current-password' : 'new-password'" :rules="[rules.password]" lazy-rules
        :hint="mode === 'register' ? 'Al menos 12 caracteres. Una frase larga es mejor que símbolos.' : undefined"
      >
        <template #append>
          <q-icon :name="showPassword ? 'visibility_off' : 'visibility'" class="cursor-pointer" @click="showPassword = !showPassword" />
        </template>
      </q-input>

      <div v-if="error" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ error }}</div>

      <q-btn type="submit" color="primary" unelevated no-caps class="w-full" :loading="busy" :label="mode === 'login' ? 'Entrar' : 'Crear cuenta'" />

      <div v-if="canRegister" class="text-xs text-slate-500 text-center">
        <template v-if="mode === 'login'">¿No tienes cuenta? <a href="#" class="text-primary hover:underline" @click.prevent="mode = 'register'; error = null">Regístrate</a></template>
        <template v-else>¿Ya tienes cuenta? <a href="#" class="text-primary hover:underline" @click.prevent="mode = 'login'; error = null">Inicia sesión</a></template>
      </div>
    </form>
  </div>
</template>
