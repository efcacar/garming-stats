<script setup lang="ts">
import { ref } from 'vue'
import { useQuasar } from 'quasar'
import { api } from '../../api/http'
import SettingsSection from './SettingsSection.vue'

const $q = useQuasar()
const current = ref('')
const next = ref('')
const busy = ref(false)
const error = ref<string | null>(null)

async function submit() {
  error.value = null
  busy.value = true
  try {
    await api.post('/api/auth/change-password', { currentPassword: current.value, newPassword: next.value })
    current.value = ''; next.value = ''
    $q.notify({ type: 'positive', message: 'Contraseña actualizada. Se han cerrado tus otras sesiones.' })
  } catch (e) { error.value = (e as Error).message } finally { busy.value = false }
}
</script>

<template>
  <SettingsSection title="Seguridad">
    <form class="px-5 py-4 space-y-3" @submit.prevent="submit">
      <div class="text-sm font-medium text-slate-200">Cambiar contraseña</div>
      <q-input v-model="current" dark filled dense type="password" label="Contraseña actual" autocomplete="current-password" />
      <q-input v-model="next" dark filled dense type="password" label="Nueva contraseña (mín. 12 caracteres)" autocomplete="new-password" />
      <div v-if="error" role="alert" class="px-3 py-2 rounded-lg text-xs border bg-red-950/40 border-red-800/50 text-red-300">{{ error }}</div>
      <q-btn type="submit" color="primary" unelevated no-caps dense class="px-3" :loading="busy" :disable="!current || next.length < 12" label="Cambiar contraseña" />
    </form>
  </SettingsSection>
</template>
