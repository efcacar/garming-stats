<script setup lang="ts">
import { t } from '../i18n'
import { onMounted, onUnmounted, ref } from 'vue'
import Sidebar from '../components/Sidebar.vue'
import ErrorBoundary from '../components/ErrorBoundary.vue'
import { useActivityStore } from '../stores/activity'

const store = useActivityStore()
const sidebarOpen = ref(false)

onMounted(async () => {
  await store.loadAll()
  store.startPolling()
})
onUnmounted(() => store.stopPolling())
</script>

<template>
  <div class="fixed inset-0 flex overflow-hidden md:pt-[env(safe-area-inset-top)] pb-[env(safe-area-inset-bottom)]">
    <div v-if="sidebarOpen" class="fixed inset-0 bg-black/50 z-30 md:hidden" @click="sidebarOpen = false" />
    <Sidebar :open="sidebarOpen" @close="sidebarOpen = false" />
    <main class="flex-1 overflow-hidden flex flex-col min-w-0">
      <div class="app-topbar md:hidden flex items-center gap-3 px-4 py-3 pt-[calc(0.75rem+env(safe-area-inset-top))] border-b border-slate-700/50 bg-slate-900 shrink-0">
        <button class="text-slate-400 hover:text-slate-200 text-xl leading-none" :aria-label="t('nav.openMenu')" @click="sidebarOpen = true">☰</button>
        <span class="text-primary font-bold text-sm tracking-tight">Garmin Stats</span>
      </div>
      <ErrorBoundary>
        <router-view />
      </ErrorBoundary>
    </main>
  </div>
</template>
