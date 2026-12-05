<script setup lang="ts">
import { computed, ref } from 'vue'
import { useQuasar } from 'quasar'
import { api } from '../../api/http'
import { useActivityStore } from '../../stores/activity'
import SettingsSection from './SettingsSection.vue'

const $q = useQuasar()
const store = useActivityStore()

const email = ref('')
const password = ref('')
const showPassword = ref(false)
const busy = ref(false)
const error = ref<string | null>(null)
const mfaSession = ref<string | null>(null)
const mfaCode = ref('')

const g = computed(() => store.garmin)
const connected = computed(() => g.value?.connected === true)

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
    if (/caducado/i.test(error.value)) mfaSession.value = null
  } finally {
    busy.value = false
  }
}

async function finishConnect() {
  mfaSession.value = null; mfaCode.value = ''; email.value = ''
  await store.loadGarminStatus()
  $q.notify({ type: 'positive', message: 'Cuenta de Garmin conectada. Sincronizando…' })
  try { await store.startSync() } catch { /* shown in sidebar */ }
}

function disconnect() {
  $q.dialog({
    title: 'Desconectar Garmin',
    message: '¿Quitar la conexión con tu cuenta de Garmin? Tus actividades guardadas se conservan salvo que marques borrarlas.',
    options: { type: 'checkbox', model: [], items: [{ label: 'Borrar también mis actividades y datos', value: 'data' }] },
    dark: true, cancel: { label: 'Cancelar', flat: true }, ok: { label: 'Desconectar', color: 'negative' }, persistent: true,
  }).onOk(async (opts: string[]) => {
    try {
      await api.del(`/api/garmin?deleteData=${opts.includes('data')}`)
      await store.loadAll()
      $q.notify({ type: 'info', message: 'Garmin desconectado.' })
    } catch (e) {
      $q.notify({ type: 'negative', message: (e as Error).message })
    }
  })
}
</script>

<template>
  <SettingsSection title="Cuenta de Garmin">
    <div class="px-5 py-4 space-y-3">
      <template v-if="connected">
        <div class="flex items-center gap-2 text-sm text-slate-200">
          <span class="w-2 h-2 rounded-full bg-green-500" />
          Conectada<span v-if="g?.displayName" class="text-slate-400"> · {{ g.displayName }}</span>
        </div>
        <div class="text-xs text-slate-500">
          Última sincronización:
          {{ g?.lastSyncAt ? new Date(g.lastSyncAt).toLocaleString('es-ES') : 'todavía ninguna' }}
        </div>
        <div v-if="g?.lastError" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ g.lastError }}</div>
        <div class="flex gap-2">
          <q-btn color="primary" unelevated no-caps dense class="px-3" :loading="store.syncing" label="Sincronizar ahora" @click="store.startSync().catch(() => {})" />
          <q-btn flat no-caps dense class="px-3 text-slate-400" label="Desconectar" @click="disconnect" />
        </div>
      </template>

      <template v-else>
        <p class="text-sm text-slate-400">
          <template v-if="g?.status === 'reauth_required'">Tu sesión de Garmin ha caducado. Introduce tus credenciales de nuevo.</template>
          <template v-else>Conecta tu cuenta de Garmin Connect para descargar tus actividades.</template>
        </p>
        <p class="text-xs text-slate-500">
          Tu contraseña de Garmin <strong>no se guarda</strong>: se usa una sola vez para iniciar sesión y solo se almacenan tokens cifrados.
        </p>

        <form v-if="!mfaSession" class="space-y-3" autocomplete="off" @submit.prevent="connect">
          <q-input v-model="email" dark filled dense type="email" label="Email de Garmin" autocomplete="off" />
          <q-input v-model="password" dark filled dense label="Contraseña de Garmin" :type="showPassword ? 'text' : 'password'" autocomplete="off">
            <template #append>
              <q-icon :name="showPassword ? 'visibility_off' : 'visibility'" class="cursor-pointer" @click="showPassword = !showPassword" />
            </template>
          </q-input>
          <q-btn type="submit" color="primary" unelevated no-caps :loading="busy" :disable="!email || !password" label="Conectar" />
          <p v-if="busy" class="text-xs text-slate-500">Iniciando sesión en Garmin… puede tardar hasta un minuto.</p>
        </form>

        <form v-else class="space-y-3" @submit.prevent="verifyMfa">
          <p class="text-sm text-slate-300">Garmin ha enviado un código de verificación a tu email o móvil.</p>
          <q-input v-model="mfaCode" dark filled dense label="Código de verificación" inputmode="numeric" maxlength="12" autocomplete="one-time-code" />
          <div class="flex gap-2">
            <q-btn type="submit" color="primary" unelevated no-caps :loading="busy" :disable="mfaCode.length < 4" label="Verificar" />
            <q-btn flat no-caps class="text-slate-400" label="Cancelar" @click="mfaSession = null; mfaCode = ''; error = null" />
          </div>
        </form>

        <div v-if="error" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ error }}</div>
      </template>
    </div>
  </SettingsSection>
</template>
