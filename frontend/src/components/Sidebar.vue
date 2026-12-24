<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useToastStore } from '../stores/toast'
import { useActivityStore } from '../stores/activity'
import { useAuthStore } from '../stores/auth'
import { t, dateTag } from '../i18n'
import { isWrappedSeason } from '../utils/wrappedSeason'

defineProps<{ open: boolean }>()
const emit = defineEmits<{ close: [] }>()

const store = useActivityStore()
const auth = useAuthStore()
const route = useRoute()
const router = useRouter()
const toast = useToastStore()

const WRAPPED_ITEM = { to: '/wrapped', labelKey: 'nav.wrapped', icon: 'M12 2l2.4 7.4H22l-6.2 4.5 2.4 7.4-6.2-4.6-6.2 4.6 2.4-7.4L2 9.4h7.6z' }
const NAV_BASE = [
  { to: '/', labelKey: 'nav.dashboard', icon: 'M3 9l9-7 9 7v11a2 2 0 01-2 2H5a2 2 0 01-2-2V9z M9 22V12h6v10' },
  { to: '/activities', labelKey: 'nav.activities', icon: 'M9 5H7a2 2 0 00-2 2v12a2 2 0 002 2h10a2 2 0 002-2V7a2 2 0 00-2-2h-2M9 5a2 2 0 002 2h2a2 2 0 002-2M9 5a2 2 0 012-2h2a2 2 0 012 2m-3 7h3m-3 4h3m-6-4h.01M9 16h.01' },
  { to: '/compare', labelKey: 'nav.compare', icon: 'M16 3h5v5M4 20L21 3M21 16v5h-5M15 15l6 6M4 4l5 5' },
  { to: '/stats', labelKey: 'nav.stats', icon: 'M9 19v-6a2 2 0 00-2-2H5a2 2 0 00-2 2v6a2 2 0 002 2h2a2 2 0 002-2zm0 0V9a2 2 0 012-2h2a2 2 0 012 2v10m-6 0a2 2 0 002 2h2a2 2 0 002-2m0 0V5a2 2 0 012-2h2a2 2 0 012 2v14a2 2 0 01-2 2h-2a2 2 0 01-2-2z' },
  { to: '/fitness', labelKey: 'nav.fitness', icon: 'M22 12h-4l-3 9L9 3l-3 9H2' },
  { to: '/zones', labelKey: 'nav.zones', icon: 'M20.84 4.61a5.5 5.5 0 00-7.78 0L12 5.67l-1.06-1.06a5.5 5.5 0 00-7.78 7.78l1.06 1.06L12 21.23l7.78-7.78 1.06-1.06a5.5 5.5 0 000-7.78z' },
  { to: '/sleep', labelKey: 'nav.sleep', icon: 'M21 12.79A9 9 0 1111.21 3 7 7 0 0021 12.79z' },
  { to: '/weight', labelKey: 'nav.weight', icon: 'M7 21h10a2 2 0 002-2v-7a2 2 0 00-2-2h-1V7a4 4 0 10-8 0v3H7a2 2 0 00-2 2v7a2 2 0 002 2z M10 10V7a2 2 0 114 0v3' },
  { to: '/performance', labelKey: 'nav.performance', icon: 'M13 2L3 14h9l-1 8 10-12h-9l1-8z' },
  { to: '/records', labelKey: 'nav.records', icon: 'M12 2l3.09 6.26L22 9.27l-5 4.87 1.18 6.88L12 17.77l-6.18 3.25L7 14.14 2 9.27l6.91-1.01L12 2z' },
  { to: '/gear', labelKey: 'nav.gear', icon: 'M9 3H5a2 2 0 00-2 2v4m6-6h10a2 2 0 012 2v4M9 3v18m0 0h10a2 2 0 002-2v-4M9 21H5a2 2 0 01-2-2v-4m0 0h18' },
  {
    to: '/settings', labelKey: 'nav.settings',
    icon: 'M12 9a3 3 0 100 6 3 3 0 000-6z M19.4 15a1.65 1.65 0 00.33 1.82l.06.06a2 2 0 010 2.83 2 2 0 01-2.83 0l-.06-.06a1.65 1.65 0 00-1.82-.33 1.65 1.65 0 00-1 1.51V21a2 2 0 01-4 0v-.09A1.65 1.65 0 009 19.4a1.65 1.65 0 00-1.82.33l-.06.06a2 2 0 01-2.83-2.83l.06-.06A1.65 1.65 0 004.68 15a1.65 1.65 0 00-1.51-1H3a2 2 0 010-4h.09A1.65 1.65 0 004.6 9a1.65 1.65 0 00-.33-1.82l-.06-.06a2 2 0 012.83-2.83l.06.06A1.65 1.65 0 009 4.68a1.65 1.65 0 001-1.51V3a2 2 0 014 0v.09a1.65 1.65 0 001 1.51 1.65 1.65 0 001.82-.33l.06-.06a2 2 0 012.83 2.83l-.06.06A1.65 1.65 0 0019.4 9a1.65 1.65 0 001.51 1H21a2 2 0 010 4h-.09a1.65 1.65 0 00-1.51 1z',
  },
]

const NAV = computed(() => {
  if (!isWrappedSeason()) return NAV_BASE
  return [NAV_BASE[0], WRAPPED_ITEM, ...NAV_BASE.slice(1)]
})

function isActive(to: string) {
  if (to === '/') return route.path === '/'
  if (to === '/activities') return route.path.startsWith('/activities') || route.path.startsWith('/activity/')
  return route.path.startsWith(to)
}

const lastSync = computed(() => {
  const at = store.garmin?.lastSyncAt ?? store.stats?.syncedAt
  return at ? new Date(at).toLocaleString(dateTag(), { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }) : null
})

async function sync() {
  try {
    await store.startSync()
  } catch (e) {
    toast.error((e as Error).message)
  }
}

async function logout() {
  await auth.logout()
  store.reset()
  router.push({ name: 'login' })
}
</script>

<template>
  <aside
    class="fixed md:static inset-y-0 left-0 z-40 w-56 shrink-0 bg-slate-900 border-r border-slate-700/50 flex flex-col h-dvh pt-[env(safe-area-inset-top)] md:pt-0 overflow-y-auto overscroll-contain transform transition-[transform,visibility] duration-200 ease-in-out"
    :class="open ? 'translate-x-0 visible' : '-translate-x-full invisible md:visible md:translate-x-0'"
  >
    <div class="px-5 py-5 border-b border-slate-700/50">
      <div class="flex items-center justify-between gap-2">
        <div class="text-primary font-bold text-lg tracking-tight">Garmin Stats</div>
        <button
          :disabled="store.syncing || !store.garmin?.connected"
          :title="t('sidebar.syncGarmin')"
          class="p-1.5 rounded-lg text-slate-500 hover:text-slate-200 hover:bg-slate-800 transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
          @click="sync"
        >
          <svg class="w-4 h-4" :class="{ 'animate-spin': store.syncing }" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
            <path d="M4 4v5h.582m15.356 2A8.001 8.001 0 004.582 9m0 0H9m11 11v-5h-.581m0 0a8.003 8.003 0 01-15.357-2m15.357 2H15" stroke-linecap="round" stroke-linejoin="round" />
          </svg>
        </button>
      </div>
      <div class="text-slate-500 text-xs mt-0.5">
        {{ store.activities.length > 0 ? t('sidebar.activitiesCount', { n: store.activities.length }) : t('sidebar.noData') }}
        <span v-if="lastSync" class="text-slate-600"> · {{ lastSync }}</span>
      </div>
      <div v-if="store.syncing" class="mt-2" role="status" aria-live="polite">
        <div class="text-xs text-primary truncate mb-1.5" :title="store.progressText">{{ store.progressText }}</div>
        <div class="flex items-center gap-2">
          <div class="h-1 flex-1 bg-slate-800 rounded-full overflow-hidden">
            <div v-if="store.progressPct != null" class="h-full rounded-full transition-all duration-500" :style="{ width: store.progressPct + '%', background: 'var(--color-primary)' }" />
            <div v-else class="h-full w-1/3 rounded-full animate-pulse" style="background: var(--color-primary)" />
          </div>
          <span v-if="store.progressPct != null" class="text-xs text-slate-500 tabular-nums shrink-0 w-8 text-right">{{ store.progressPct }}%</span>
        </div>
      </div>
      <div v-if="store.syncError" role="alert" class="text-xs text-red-400 mt-1 leading-tight whitespace-pre-wrap break-words max-h-40 overflow-y-auto">{{ store.syncError }}</div>
      <router-link
        v-else-if="store.garmin && !store.garmin.connected"
        to="/account"
        class="block text-xs text-amber-400 mt-1 leading-tight hover:underline"
        @click="emit('close')"
      >
        {{ store.garmin.status === 'reauth_required' ? t('sidebar.reconnect') : t('sidebar.connect') }}
      </router-link>
    </div>

    <nav class="flex-1 py-4 px-2 space-y-0.5">
      <router-link
        v-for="item in NAV"
        :key="item.to"
        :to="item.to"
        class="flex items-center gap-3 px-3 py-2.5 rounded-lg text-sm transition-colors"
        :class="isActive(item.to) ? 'font-medium' : 'text-slate-400 hover:text-slate-200 hover:bg-slate-800'"
        :style="isActive(item.to) ? { background: 'color-mix(in srgb, var(--color-primary) 20%, transparent)', color: 'var(--color-primary)' } : undefined"
        @click="emit('close')"
      >
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" class="w-[18px] h-[18px] shrink-0">
          <path :d="item.icon" />
        </svg>
        {{ t(item.labelKey) }}
      </router-link>
    </nav>

    <div class="sidebar-user sticky bottom-0 px-3 pt-3 border-t border-slate-700/50">
      <div class="flex items-stretch rounded-xl border overflow-hidden transition-colors" :class="route.path.startsWith('/account') ? 'border-primary/40 bg-slate-800' : 'border-slate-700/50 bg-slate-800/40 hover:bg-slate-800'">
        <router-link to="/account" class="flex-1 min-w-0 px-3 py-2.5" :title="auth.user?.email" @click="emit('close')">
          <span class="block text-sm font-medium text-slate-200 truncate">{{ auth.user?.displayName || auth.user?.email }}</span>
          <span class="block text-xs text-slate-500 truncate">{{ auth.user?.isAdmin ? t('sidebar.adminAccount') : t('sidebar.myAccount') }}</span>
        </router-link>
        <button type="button" class="shrink-0 w-11 flex items-center justify-center border-l border-slate-700/50 text-slate-500 hover:text-red-400 hover:bg-slate-700/50 transition-colors" :title="t('sidebar.logout')" :aria-label="t('sidebar.logout')" @click="logout">
          <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round" class="w-[18px] h-[18px]" aria-hidden="true"><path d="M9 21H5a2 2 0 01-2-2V5a2 2 0 012-2h4M16 17l5-5-5-5M21 12H9" /></svg>
        </button>
      </div>
    </div>
  </aside>
</template>
