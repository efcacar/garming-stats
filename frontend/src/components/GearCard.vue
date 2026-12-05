<script setup lang="ts">
import { t, dateTag } from '../i18n'
import { computed } from 'vue'
import type { GearItem } from '../types/garmin'
import { fmtNum, gearTypeLabel } from '../utils/formatters'

const props = defineProps<{ item: GearItem }>()
const ICONS: Record<string, string> = { Shoes: '👟', Bike: '🚴', Wetsuit: '🤿', Watch: '⌚' }
const fmtDist = (km: number | null) => (km == null ? '–' : `${km.toLocaleString(dateTag(), { maximumFractionDigits: 1 })} km`)

const icon = computed(() => ICONS[props.item.type] ?? '🏃')
const retired = computed(() => props.item.status === 'retired' || (props.item.dateEnd != null && props.item.dateEnd < new Date().toISOString().slice(0, 10)))
const usedKm = computed(() => (props.item.totalDistance != null ? props.item.totalDistance / 1000 : null))
const maxKm = computed(() => (props.item.maxMeters != null ? props.item.maxMeters / 1000 : null))
const pct = computed(() => (usedKm.value != null && maxKm.value != null && maxKm.value > 0 ? Math.min((usedKm.value / maxKm.value) * 100, 100) : null))
const barColor = computed(() => (pct.value == null ? '#22c55e' : pct.value >= 90 ? '#ef4444' : pct.value >= 70 ? '#f97316' : '#22c55e'))
</script>

<template>
  <div class="bg-slate-800/60 border rounded-xl p-5 transition-colors" :class="retired ? 'border-slate-700/30 opacity-60' : 'border-slate-700/50 hover:border-slate-600/60'">
    <div class="flex items-start gap-3 mb-3">
      <span class="text-2xl">{{ icon }}</span>
      <div class="flex-1 min-w-0">
        <div class="flex items-center gap-2">
          <div class="text-sm font-semibold text-slate-200 truncate">{{ item.name }}</div>
          <span v-if="retired" class="text-xs px-1.5 py-0.5 rounded bg-slate-700 text-slate-400 shrink-0">{{ t('gear.retiredLower') }}</span>
        </div>
        <div class="text-xs text-slate-500 mt-0.5">{{ gearTypeLabel(item.type) }}</div>
      </div>
    </div>

    <div class="grid grid-cols-2 gap-3 mb-3">
      <div><div class="text-xs text-slate-500">{{ t('m.distance') }}</div><div class="text-sm font-mono font-semibold text-slate-200">{{ fmtDist(usedKm) }}</div></div>
      <div><div class="text-xs text-slate-500">{{ t('nav.activities') }}</div><div class="text-sm font-mono font-semibold text-slate-200">{{ item.totalActivities != null ? fmtNum(item.totalActivities) : '–' }}</div></div>
      <div v-if="item.dateBegin"><div class="text-xs text-slate-500">{{ t('gear.since') }}</div><div class="text-xs text-slate-400">{{ item.dateBegin }}</div></div>
      <div v-if="maxKm != null"><div class="text-xs text-slate-500">{{ t('gear.life') }}</div><div class="text-xs text-slate-400">{{ fmtDist(maxKm) }}</div></div>
    </div>

    <div v-if="pct != null">
      <div class="flex justify-between text-xs mb-1"><span class="text-slate-500">{{ t('gear.wear') }}</span><span :style="{ color: barColor }">{{ pct.toFixed(0) }}%</span></div>
      <div class="h-1.5 bg-slate-700 rounded-full overflow-hidden"><div class="h-full rounded-full transition-all" :style="{ width: `${pct}%`, background: barColor }" /></div>
    </div>
  </div>
</template>
