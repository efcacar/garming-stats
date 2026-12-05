<script setup lang="ts">
import { computed } from 'vue'
import { t, type Locale } from '../../i18n'
import { useActivityStore } from '../../stores/activity'
import type { UserSettings } from '../../types/garmin'
import LanguageSelect from '../LanguageSelect.vue'

const store = useActivityStore()
const settings = computed(() => store.settings)

const COLORS = [
  { color: '#3b82f6', key: 'blue' }, { color: '#6366f1', key: 'indigo' }, { color: '#8b5cf6', key: 'violet' },
  { color: '#ec4899', key: 'pink' }, { color: '#ef4444', key: 'red' }, { color: '#f97316', key: 'orange' },
  { color: '#eab308', key: 'yellow' }, { color: '#22c55e', key: 'green' }, { color: '#14b8a6', key: 'teal' },
  { color: '#64748b', key: 'gray' },
]
const THEMES = [
  { value: 'system', icon: '💻', key: 'appearance.system' },
  { value: 'light', icon: '☀️', key: 'appearance.light' },
  { value: 'dark', icon: '🌙', key: 'appearance.dark' },
] as const

function set<K extends keyof UserSettings>(key: K, value: UserSettings[K]) {
  store.updateSettings({ [key]: value } as Partial<UserSettings>)
}
</script>

<template>
  <div class="px-5 py-4 flex items-center justify-between gap-3">
    <div class="text-sm font-medium text-slate-200">{{ t('appearance.language') }}</div>
    <LanguageSelect @change="(l: Locale) => set('language', l)" />
  </div>
  <div class="px-5 py-4 flex items-center justify-between gap-3">
    <div class="text-sm font-medium text-slate-200">{{ t('appearance.theme') }}</div>
    <div class="flex bg-slate-900 rounded-lg p-0.5 gap-0.5">
      <button
        v-for="th in THEMES" :key="th.value" type="button"
        class="px-3 py-1.5 rounded-md text-sm transition-colors"
        :class="settings.theme === th.value ? 'bg-primary text-white' : 'text-slate-400 hover:text-slate-200'"
        @click="set('theme', th.value)"
      >{{ th.icon }} {{ t(th.key) }}</button>
    </div>
  </div>
  <div class="px-5 py-4">
    <div class="text-sm font-medium text-slate-200 mb-3">{{ t('appearance.color') }}</div>
    <div class="flex flex-wrap items-center gap-2">
      <button
        v-for="c in COLORS" :key="c.color" type="button" :title="t('color.' + c.key)" :aria-label="t('color.' + c.key)"
        class="w-6 h-6 rounded-full transition-transform hover:scale-110"
        :style="{ background: c.color, outline: settings.primaryColor === c.color ? `2px solid ${c.color}` : '2px solid transparent', outlineOffset: '2px' }"
        @click="set('primaryColor', c.color)"
      />
      <input type="color" :value="settings.primaryColor" :title="t('appearance.customColor')" :aria-label="t('appearance.customColor')" class="w-6 h-6 rounded cursor-pointer border border-slate-600 bg-transparent" @input="set('primaryColor', ($event.target as HTMLInputElement).value)">
    </div>
    <div class="flex items-center gap-2 text-xs text-slate-500 mt-3">
      <div class="w-3 h-3 rounded-full" :style="{ background: settings.primaryColor }" />
      {{ t('appearance.currentColor') }} <code class="text-slate-400">{{ settings.primaryColor }}</code>
    </div>
  </div>
</template>
