<script setup lang="ts">
import { t } from '../i18n'
import { computed } from 'vue'
import { storeToRefs } from 'pinia'
import { useActivityStore } from '../stores/activity'
import type { GearItem } from '../types/garmin'
import GearCard from '../components/GearCard.vue'
import { gearTypeLabel } from '../utils/formatters'

const { gear } = storeToRefs(useActivityStore())
const today = new Date().toISOString().slice(0, 10)
const active = computed(() => gear.value.filter(g => g.status !== 'retired' && (!g.dateEnd || g.dateEnd >= today)))
const retired = computed(() => gear.value.filter(g => !active.value.includes(g)))
const groups = computed(() => {
  const out: Record<string, GearItem[]> = {}
  for (const g of active.value) (out[gearTypeLabel(g.type)] ??= []).push(g)
  return Object.entries(out)
})
</script>

<template>
  <div v-if="gear.length === 0" class="flex-1 flex items-center justify-center text-slate-500 text-sm">
    {{ t('gear.empty') }}
  </div>
  <div v-else class="flex-1 p-6 overflow-y-auto">
    <h1 class="text-xl font-bold text-slate-100 mb-1">{{ t('nav.gear') }}</h1>
    <p class="text-sm text-slate-500 mb-6">{{ gear.length }} elementos registrados en Garmin Connect</p>
    <div v-for="[type, items] in groups" :key="type" class="mb-6">
      <h2 class="text-xs text-slate-500 uppercase tracking-wider mb-3">{{ type }}</h2>
      <div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3"><GearCard v-for="item in items" :key="item.uuid" :item="item" /></div>
    </div>
    <div v-if="retired.length" class="mt-4">
      <h2 class="text-xs text-slate-500 uppercase tracking-wider mb-3">{{ t('gear.retired') }}</h2>
      <div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3"><GearCard v-for="item in retired" :key="item.uuid" :item="item" /></div>
    </div>
  </div>
</template>
