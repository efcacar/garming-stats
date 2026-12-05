<script setup lang="ts">
import { computed, ref } from 'vue'
import { api } from '../api/http'
import { useActivityStore } from '../stores/activity'
import type { UserSettings } from '../types/garmin'
import { t } from '../i18n'
import SettingsSection from '../components/settings/SettingsSection.vue'
import FieldRow from '../components/settings/FieldRow.vue'

const store = useActivityStore()
const settings = computed(() => store.settings)
const importing = ref(false)
const importMsg = ref<{ ok: boolean; text: string } | null>(null)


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
      const labels: Record<string, string> = { maxHR: t('settings.maxHr'), lthrRunning: 'LTHR', thresholdPace: t('settings.thresholdPaceLabel') }
      const imported = Object.entries(partial).map(([k, v]) => {
        const formatted = k === 'thresholdPace' && typeof v === 'number' ? `${Math.floor(v / 60)}:${String(v % 60).padStart(2, '0')}/km` : v
        return `${labels[k]} = ${formatted}`
      }).join(', ')
      importMsg.value = { ok: true, text: `${t('settings.imported', { list: imported })}${data.warnings?.length ? ` · ${data.warnings[0]}` : ''}` }
    } else {
      importMsg.value = { ok: false, text: data.warnings?.join('; ') || t('settings.nothingFound') }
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
    <h1 class="text-xl font-bold text-slate-100 mb-1">{{ t('settings.title') }}</h1>
    <p class="text-sm text-slate-500 mb-6">{{ t('settings.subtitle') }}</p>

    <div class="grid grid-cols-1 lg:grid-cols-2 gap-4 items-start">
      <div class="space-y-4">
        <SettingsSection :title="t('settings.physiology')">
          <FieldRow :label="t('settings.maxHr')" :hint="t('settings.maxHrHint')" unit="bpm" :model-value="settings.maxHR" :min="140" :max="220" @update:model-value="set('maxHR', $event)" />
          <FieldRow :label="t('settings.lthr')" :hint="t('settings.lthrHint')" unit="bpm" :model-value="settings.lthrRunning" :min="120" :max="200" @update:model-value="set('lthrRunning', $event)" />
          <FieldRow :label="t('settings.ftp')" :hint="t('settings.ftpHint')" unit="W" :model-value="settings.ftp" :min="100" :max="500" @update:model-value="set('ftp', $event)" />
          <div class="px-5 py-4">
            <div class="flex items-center justify-between mb-2">
              <div>
                <div class="text-sm font-medium text-slate-200">{{ t('settings.pace') }}</div>
                <div class="text-xs text-slate-500 mt-0.5">{{ t('settings.paceHint') }}</div>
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

      </div>

      <div class="space-y-4">
        <SettingsSection :title="t('settings.importTitle')">
          <div class="px-5 py-4">
            <p class="text-sm text-slate-400 mb-4">{{ t('settings.importIntro') }}</p>
            <div v-if="importMsg" class="mb-4 px-4 py-2.5 rounded-lg text-xs border" :class="importMsg.ok ? 'bg-green-950/40 border-green-800/50 text-green-300' : 'bg-red-950/40 border-red-800/50 text-red-300'">{{ importMsg.text }}</div>
            <button
              :disabled="importing || !store.garmin?.connected"
              class="flex items-center gap-2 px-4 py-2 rounded-lg bg-primary hover:bg-primary/90 text-white text-sm font-medium transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
              @click="handleImport"
            >
              <svg class="w-4 h-4" :class="{ 'animate-spin': importing }" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <path d="M4 4v5h.582m15.356 2A8.001 8.001 0 004.582 9m0 0H9m11 11v-5h-.581m0 0a8.003 8.003 0 01-15.357-2m15.357 2H15" stroke-linecap="round" stroke-linejoin="round" />
              </svg>
              {{ importing ? t('settings.importing') : t('settings.importBtn') }}
            </button>
          </div>
        </SettingsSection>

        <p class="text-xs text-slate-600 px-1">{{ t('settings.footer') }}</p>
      </div>
    </div>
  </div>
</template>
