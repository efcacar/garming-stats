<script setup lang="ts">
import { computed, ref } from 'vue'
import { api } from '../api/http'
import { useActivityStore } from '../stores/activity'
import type { UserSettings } from '../types/garmin'
import SettingsSection from '../components/settings/SettingsSection.vue'
import FieldRow from '../components/settings/FieldRow.vue'
import GarminAccount from '../components/settings/GarminAccount.vue'
import ExternalRefresh from '../components/settings/ExternalRefresh.vue'
import ChangePassword from '../components/settings/ChangePassword.vue'
import Invitations from '../components/settings/Invitations.vue'
import { useAuthStore } from '../stores/auth'

const store = useActivityStore()
const settings = computed(() => store.settings)
const auth = useAuthStore()
const importing = ref(false)
const importMsg = ref<{ ok: boolean; text: string } | null>(null)

const COLORS = [
  { color: '#3b82f6', label: 'Azul' }, { color: '#6366f1', label: 'Índigo' }, { color: '#8b5cf6', label: 'Violeta' },
  { color: '#ec4899', label: 'Rosa' }, { color: '#ef4444', label: 'Rojo' }, { color: '#f97316', label: 'Naranja' },
  { color: '#eab308', label: 'Amarillo' }, { color: '#22c55e', label: 'Verde' }, { color: '#14b8a6', label: 'Turquesa' },
  { color: '#64748b', label: 'Gris' },
]

function set<K extends keyof UserSettings>(key: K, value: UserSettings[K]) {
  store.updateSettings({ [key]: value } as Partial<UserSettings>)
}

const paceMin = computed(() => Math.floor(settings.value.thresholdPace / 60))
const paceSec = computed(() => settings.value.thresholdPace % 60)

async function handleImport() {
  importing.value = true
  importMsg.value = null
  try {
    const data = await api.post<{ maxHR?: number; lthrRunning?: number; thresholdPace?: number; warnings?: string[] }>('/api/garmin/import-settings')
    const partial: Partial<UserSettings> = {}
    if (data.maxHR) partial.maxHR = data.maxHR
    if (data.lthrRunning) partial.lthrRunning = data.lthrRunning
    if (data.thresholdPace) partial.thresholdPace = data.thresholdPace
    if (Object.keys(partial).length > 0) {
      store.updateSettings(partial)
      const labels: Record<string, string> = { maxHR: 'FC Máx', lthrRunning: 'LTHR', thresholdPace: 'Ritmo umbral' }
      const imported = Object.entries(partial).map(([k, v]) => {
        const formatted = k === 'thresholdPace' && typeof v === 'number' ? `${Math.floor(v / 60)}:${String(v % 60).padStart(2, '0')}/km` : v
        return `${labels[k]} = ${formatted}`
      }).join(', ')
      importMsg.value = { ok: true, text: `Importado: ${imported}${data.warnings?.length ? ` · ${data.warnings[0]}` : ''}` }
    } else {
      importMsg.value = { ok: false, text: data.warnings?.join('; ') || 'No se encontraron datos en Garmin' }
    }
  } catch (e) {
    importMsg.value = { ok: false, text: (e as Error).message }
  } finally {
    importing.value = false
  }
}
</script>

<template>
  <div class="flex-1 p-6 overflow-y-auto">
    <h1 class="text-xl font-bold text-slate-100 mb-1">Ajustes</h1>
    <p class="text-sm text-slate-500 mb-6">Tu cuenta de Garmin y los parámetros fisiológicos para el cálculo de zonas y TSS.</p>

    <div class="grid grid-cols-1 lg:grid-cols-2 gap-4 items-start">
      <div class="space-y-4">
        <GarminAccount />

        <SettingsSection title="Fisiología">
          <FieldRow label="FC Máxima" hint="Usada para calcular zonas Z1–Z5" unit="bpm" :model-value="settings.maxHR" :min="140" :max="220" @update:model-value="set('maxHR', $event)" />
          <FieldRow label="FC Umbral Láctico · Running" hint="Suele ser el 87–93 % de FC máx" unit="bpm" :model-value="settings.lthrRunning" :min="120" :max="200" @update:model-value="set('lthrRunning', $event)" />
          <FieldRow label="FTP · Ciclismo" hint="Potencia que mantienes ~1 hora" unit="W" :model-value="settings.ftp" :min="100" :max="500" @update:model-value="set('ftp', $event)" />
          <div class="px-5 py-4">
            <div class="flex items-center justify-between mb-2">
              <div>
                <div class="text-sm font-medium text-slate-200">Ritmo en Umbral · Running</div>
                <div class="text-xs text-slate-500 mt-0.5">Ritmo láctico para calcular TSS</div>
              </div>
              <div class="flex items-center gap-1.5 ml-6 shrink-0">
                <input type="number" :value="paceMin" min="3" max="8" class="w-14 bg-slate-900 border border-slate-700 rounded-lg px-2 py-1.5 text-sm text-slate-100 text-center tabular-nums focus:outline-none focus:border-primary transition-colors" @input="set('thresholdPace', Number(($event.target as HTMLInputElement).value) * 60 + paceSec)" />
                <span class="text-xs text-slate-500">:</span>
                <input type="number" :value="String(paceSec).padStart(2, '0')" min="0" max="59" class="w-14 bg-slate-900 border border-slate-700 rounded-lg px-2 py-1.5 text-sm text-slate-100 text-center tabular-nums focus:outline-none focus:border-primary transition-colors" @input="set('thresholdPace', paceMin * 60 + Number(($event.target as HTMLInputElement).value))" />
                <span class="text-xs text-slate-500">/km</span>
              </div>
            </div>
          </div>
        </SettingsSection>

        <ChangePassword />
        <Invitations v-if="auth.user?.isAdmin" />
      </div>

      <div class="space-y-4">
        <SettingsSection title="Apariencia">
          <div class="px-5 py-4 flex items-center justify-between border-b border-slate-700/40">
            <div class="text-sm font-medium text-slate-200">Tema</div>
            <div class="flex bg-slate-900 rounded-lg p-0.5 gap-0.5">
              <button
                v-for="t in (['dark', 'light'] as const)" :key="t"
                class="px-4 py-1.5 rounded-md text-sm transition-colors"
                :class="settings.theme === t ? 'bg-primary text-white' : 'text-slate-400 hover:text-slate-200'"
                @click="set('theme', t)"
              >{{ t === 'dark' ? '🌙 Oscuro' : '☀️ Claro' }}</button>
            </div>
          </div>
          <div class="px-5 py-4">
            <div class="flex items-center justify-between mb-3">
              <div class="text-sm font-medium text-slate-200">Color primario</div>
              <div class="flex items-center gap-1.5">
                <button
                  v-for="c in COLORS" :key="c.color" :title="c.label"
                  class="w-6 h-6 rounded-full transition-transform hover:scale-110"
                  :style="{ background: c.color, outline: settings.primaryColor === c.color ? `2px solid ${c.color}` : '2px solid transparent', outlineOffset: '2px' }"
                  @click="set('primaryColor', c.color)"
                />
                <input type="color" :value="settings.primaryColor" title="Color personalizado" class="w-6 h-6 rounded cursor-pointer border border-slate-600 bg-transparent" @input="set('primaryColor', ($event.target as HTMLInputElement).value)" />
              </div>
            </div>
            <div class="flex items-center gap-2 text-xs text-slate-500">
              <div class="w-3 h-3 rounded-full" :style="{ background: settings.primaryColor }" />
              Color actual: <code class="text-slate-400">{{ settings.primaryColor }}</code>
            </div>
          </div>
        </SettingsSection>

        <SettingsSection title="Importar desde Garmin">
          <div class="px-5 py-4">
            <p class="text-sm text-slate-400 mb-4">Importa la FC máxima y los umbrales de carrera disponibles en Garmin Connect. Si Garmin no da la FC umbral, se estima a partir de la FC máxima.</p>
            <div v-if="importMsg" class="mb-4 px-4 py-2.5 rounded-lg text-xs border" :class="importMsg.ok ? 'bg-green-950/40 border-green-800/50 text-green-300' : 'bg-red-950/40 border-red-800/50 text-red-300'">{{ importMsg.text }}</div>
            <button
              :disabled="importing || !store.garmin?.connected"
              class="flex items-center gap-2 px-4 py-2 rounded-lg bg-primary hover:bg-primary/90 text-white text-sm font-medium transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
              @click="handleImport"
            >
              <svg class="w-4 h-4" :class="{ 'animate-spin': importing }" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <path d="M4 4v5h.582m15.356 2A8.001 8.001 0 004.582 9m0 0H9m11 11v-5h-.581m0 0a8.003 8.003 0 01-15.357-2m15.357 2H15" stroke-linecap="round" stroke-linejoin="round" />
              </svg>
              {{ importing ? 'Importando…' : 'Importar parámetros' }}
            </button>
          </div>
        </SettingsSection>

        <ExternalRefresh />

        <p class="text-xs text-slate-600 px-1">Los ajustes se guardan en tu cuenta (base de datos) y afectan retroactivamente a todos los cálculos.</p>
      </div>
    </div>
  </div>
</template>
