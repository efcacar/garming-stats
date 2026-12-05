<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useQuasar } from 'quasar'
import { api } from '../../api/http'
import SettingsSection from './SettingsSection.vue'

const $q = useQuasar()
const info = ref<{ exists: boolean; createdAt: string | null; lastUsedAt: string | null } | null>(null)
const token = ref<string | null>(null) // shown once, never persisted client-side
const busy = ref(false)

const origin = window.location.origin

async function load() { info.value = await api.get<NonNullable<typeof info.value>>('/api/settings/sync-token').catch(() => null) }
onMounted(load)

async function generate() {
  busy.value = true
  try {
    token.value = (await api.post<{ token: string }>('/api/settings/sync-token')).token
    await load()
  } catch (e) { $q.notify({ type: 'negative', message: (e as Error).message }) } finally { busy.value = false }
}

async function revoke() {
  await api.del('/api/settings/sync-token')
  token.value = null
  await load()
}

async function copy(text: string) {
  await navigator.clipboard.writeText(text)
  $q.notify({ type: 'positive', message: 'Copiado', timeout: 1200 })
}

const curl = () => `curl -X POST ${origin}/api/external/sync -H "Authorization: Bearer ${token.value ?? '<TOKEN>'}"`
</script>

<template>
  <SettingsSection title="Refresco desde fuera">
    <div class="px-5 py-4 space-y-3">
      <p class="text-sm text-slate-400">
        Un token personal permite lanzar desde fuera (cron, atajo del móvil, script) la descarga de las actividades
        que todavía no están en la aplicación. Solo puede hacer eso, y solo con tu cuenta.
      </p>

      <div v-if="token" class="space-y-2">
        <div class="px-3 py-2 rounded-lg text-xs border bg-amber-950/30 border-amber-800/40 text-amber-200">
          Copia el token ahora: no se volverá a mostrar.
        </div>
        <div class="flex items-center gap-2">
          <code class="flex-1 min-w-0 truncate bg-slate-900 border border-slate-700 rounded-lg px-3 py-2 text-xs text-slate-200">{{ token }}</code>
          <q-btn flat dense no-caps label="Copiar" class="text-slate-300" @click="copy(token!)" />
        </div>
        <pre class="bg-slate-900 border border-slate-700 rounded-lg p-3 text-xs text-slate-300 overflow-x-auto whitespace-pre-wrap break-all">{{ curl() }}</pre>
        <q-btn flat dense no-caps label="Copiar comando" class="text-slate-300" @click="copy(curl())" />
      </div>

      <div v-else-if="info?.exists" class="text-xs text-slate-500">
        Token activo desde {{ info.createdAt ? new Date(info.createdAt).toLocaleDateString('es-ES') : '—' }}
        · último uso: {{ info.lastUsedAt ? new Date(info.lastUsedAt).toLocaleString('es-ES') : 'nunca' }}
      </div>

      <div class="flex gap-2">
        <q-btn color="primary" unelevated no-caps dense class="px-3" :loading="busy" :label="info?.exists ? 'Regenerar token' : 'Generar token'" @click="generate" />
        <q-btn v-if="info?.exists" flat no-caps dense class="px-3 text-slate-400" label="Revocar" @click="revoke" />
      </div>
    </div>
  </SettingsSection>
</template>
