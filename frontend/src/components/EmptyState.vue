<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import { useActivityStore } from '../stores/activity'

const store = useActivityStore()
const connected = computed(() => store.garmin?.connected === true)
</script>

<template>
  <div class="flex-1 p-8 max-w-2xl">
    <div class="bg-amber-950/40 border border-amber-800/50 rounded-xl p-6">
      <h2 class="text-amber-300 font-medium text-lg mb-2">{{ t('empty.title') }}</h2>
      <template v-if="!connected">
        <p class="text-sm text-slate-300">{{ t('empty.connect') }}</p>
        <router-link to="/account" class="inline-block mt-4 px-4 py-2 rounded-lg bg-primary text-white text-sm font-medium">{{ t('empty.goAccount') }}</router-link>
      </template>
      <template v-else-if="store.syncing">
        <p class="text-sm text-slate-300 animate-pulse">{{ t('empty.syncing') }}</p>
      </template>
      <template v-else>
        <p class="text-sm text-slate-300">{{ t('empty.none') }}</p>
        <button class="mt-4 px-4 py-2 rounded-lg bg-primary text-white text-sm font-medium" @click="store.startSync().catch(() => {})">{{ t('empty.syncNow') }}</button>
      </template>
    </div>
  </div>
</template>
