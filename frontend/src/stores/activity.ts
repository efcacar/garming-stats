import { defineStore } from 'pinia'
import { ref } from 'vue'
import { api } from '../api/http'
import type { ActivitySummary, ActivityDetail, GlobalStats, UserSettings, GarminRecords, SleepEntry, GearItem, WeightEntry } from '../types/garmin'
import { DEFAULT_SETTINGS } from '../types/garmin'

function systemTheme(): 'dark' | 'light' {
  return window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'
}

export function applyTheme(theme: 'dark' | 'light') {
  document.documentElement.dataset.theme = theme
}

export function applyPrimaryColor(color: string) {
  document.documentElement.style.setProperty('--color-primary', color)
  document.documentElement.style.setProperty('--q-primary', color) // keep Quasar components on the same accent
  let el = document.getElementById('primary-color-overrides') as HTMLStyleElement | null
  if (!el) {
    el = document.createElement('style')
    el.id = 'primary-color-overrides'
    document.head.appendChild(el)
  }
  el.textContent = `
    .bg-primary, [class*="bg-primary"]:not([class*="bg-primary/"]) { background-color: ${color} !important; }
    .bg-primary\\/20 { background-color: ${color}33 !important; }
    .bg-primary\\/90 { background-color: ${color}e6 !important; }
    .text-primary { color: ${color} !important; }
    .text-primary\\/80 { color: ${color}cc !important; }
    .border-primary { border-color: ${color} !important; }
    input[type=range] { accent-color: ${color} !important; }
  `
}

export interface GarminStatus {
  connected: boolean
  status: 'connected' | 'reauth_required' | 'disconnected'
  displayName: string | null
  lastSyncAt: string | null
  lastError: string | null
  syncing: boolean
}

export interface SyncStatus { syncing: boolean; dataRevision: number; lastSyncAt: string | null; lastError: string | null; status: string }

/** Extra, free-form UI preferences stored with the user's settings (e.g. weekly summary metrics). */
export type UiPreferences = Record<string, unknown>

export const useActivityStore = defineStore('activity', () => {
  const activities = ref<ActivitySummary[]>([])
  const stats = ref<GlobalStats | null>(null)
  const records = ref<GarminRecords | null>(null)
  const sleep = ref<SleepEntry[]>([])
  const gear = ref<GearItem[]>([])
  const weight = ref<WeightEntry[]>([])
  const settings = ref<UserSettings>({ ...DEFAULT_SETTINGS })
  const uiPreferences = ref<UiPreferences>({})
  const loading = ref(false)
  const error = ref<string | null>(null)
  const detailCache = ref<Record<number, ActivityDetail>>({})

  const garmin = ref<GarminStatus | null>(null)
  const syncing = ref(false)
  const syncError = ref<string | null>(null)
  let revision: number | null = null
  let pollTimer: ReturnType<typeof setInterval> | null = null

  async function optional<T>(url: string): Promise<T | null> {
    try { return await api.get<T>(url) } catch { return null }
  }

  async function loadActivities() {
    loading.value = true
    error.value = null
    try {
      const data = await api.get<ActivitySummary[]>('/api/activities')
      data.sort((a, b) => b.startTime.localeCompare(a.startTime))
      activities.value = data
      detailCache.value = {}
    } catch (e) {
      error.value = (e as Error).message
    } finally {
      loading.value = false
    }
  }

  async function loadStats() { stats.value = (await optional<GlobalStats>('/api/stats')) ?? stats.value }
  async function loadRecords() { records.value = (await optional<GarminRecords>('/api/records')) ?? records.value }
  async function loadSleep() { sleep.value = (await optional<SleepEntry[]>('/api/sleep')) ?? sleep.value }
  async function loadGear() { gear.value = (await optional<GearItem[]>('/api/gear')) ?? gear.value }
  async function loadWeight() {
    const data = await optional<WeightEntry[]>('/api/weight')
    if (data) weight.value = data.sort((a, b) => a.date.localeCompare(b.date))
  }

  async function loadSettings() {
    const data = await optional<UserSettings & { uiPreferences?: UiPreferences }>('/api/settings')
    if (!data) { applyTheme(systemTheme()); applyPrimaryColor(DEFAULT_SETTINGS.primaryColor); return }
    const { uiPreferences: prefs, ...rest } = data
    settings.value = { ...DEFAULT_SETTINGS, ...rest }
    uiPreferences.value = prefs ?? {}
    applyTheme(settings.value.theme)
    applyPrimaryColor(settings.value.primaryColor)
  }

  let saveTimer: ReturnType<typeof setTimeout> | null = null
  async function persistSettings() {
    try { await api.put('/api/settings', { ...settings.value, uiPreferences: uiPreferences.value }) } catch { /* best-effort */ }
  }
  function scheduleSave() {
    if (saveTimer) clearTimeout(saveTimer)
    saveTimer = setTimeout(persistSettings, 400)
  }

  function updateSettings(s: Partial<UserSettings>) {
    settings.value = { ...settings.value, ...s }
    if (s.theme) applyTheme(s.theme)
    if (s.primaryColor) applyPrimaryColor(s.primaryColor)
    scheduleSave()
  }

  function setUiPreference(key: string, value: unknown) {
    uiPreferences.value = { ...uiPreferences.value, [key]: value }
    scheduleSave()
  }

  async function loadDetail(id: number): Promise<ActivityDetail | null> {
    const cached = detailCache.value[id]
    if (cached) return cached
    try {
      const detail = await api.get<ActivityDetail>(`/api/activities/${id}`)
      detailCache.value = { ...detailCache.value, [id]: detail }
      return detail
    } catch { return null }
  }

  function invalidateDetail(id: number) {
    const { [id]: _removed, ...rest } = detailCache.value
    detailCache.value = rest
  }

  async function loadGarminStatus() {
    garmin.value = await optional<GarminStatus>('/api/garmin')
  }

  async function loadAll() {
    await Promise.all([loadActivities(), loadStats(), loadSettings(), loadRecords(), loadSleep(), loadGear(), loadWeight(), loadGarminStatus()])
  }

  function reset() {
    activities.value = []; stats.value = null; records.value = null; sleep.value = []; gear.value = []; weight.value = []
    settings.value = { ...DEFAULT_SETTINGS }; uiPreferences.value = {}; detailCache.value = {}; garmin.value = null
    revision = null; syncing.value = false; syncError.value = null
    stopPolling()
  }

  // ---- Sync ---------------------------------------------------------------------------------------------------------
  async function checkSync() {
    try {
      const s = await api.get<SyncStatus>('/api/sync/status')
      const wasSyncing = syncing.value
      syncing.value = s.syncing
      if (revision !== s.dataRevision) {
        const first = revision === null
        revision = s.dataRevision
        if (!first) await Promise.all([loadActivities(), loadStats()])
      }
      if (wasSyncing && !s.syncing) {
        syncError.value = s.lastError
        await Promise.all([loadActivities(), loadStats(), loadRecords(), loadSleep(), loadGear(), loadWeight(), loadSettings(), loadGarminStatus()])
      }
      return s
    } catch { return null }
  }

  function startPolling(interval = 3000) {
    if (pollTimer) return
    checkSync()
    pollTimer = setInterval(checkSync, interval)
  }
  function stopPolling() { if (pollTimer) { clearInterval(pollTimer); pollTimer = null } }

  /** Starts a full incremental sync (new activities + sleep/weight/gear/records). */
  async function startSync() {
    syncError.value = null
    try {
      await api.post('/api/sync')
      syncing.value = true
    } catch (e) {
      syncError.value = (e as Error).message
      throw e
    }
  }

  /** Re-downloads one activity's details (samples, laps, zones, route, gear). */
  async function refreshActivity(id: number) {
    syncError.value = null
    await api.post(`/api/activities/${id}/refresh`)
    syncing.value = true
    invalidateDetail(id)
  }

  return {
    activities, stats, records, sleep, gear, weight, settings, uiPreferences, loading, error, detailCache,
    garmin, syncing, syncError,
    loadActivities, loadStats, loadRecords, loadSleep, loadGear, loadWeight, loadSettings, loadGarminStatus, loadAll, reset,
    updateSettings, setUiPreference, persistSettings, loadDetail, invalidateDetail,
    checkSync, startPolling, stopPolling, startSync, refreshActivity,
  }
})
