<script setup lang="ts">
import { t, dateTag } from '../i18n'
import { computed, ref } from 'vue'
import type { ActivitySample, Lap, Sport, WorkoutBlock, WorkoutTarget } from '../types/garmin'
import { formatDuration, formatPace } from '../utils/formatters'
import { distanceSplits as splitSamples } from '../utils/distanceSplits'
import PartialsTable from './PartialsTable.vue'

const props = defineProps<{ blocks: WorkoutBlock[] | undefined; targets?: WorkoutTarget[]; laps: Lap[]; sport: Sport; samples?: ActivitySample[] }>()

const BLOCK_STYLES: Record<string, { label: string; color: string }> = {
  INTERVAL_WARMUP: { label: t('wb.warmup'), color: '#f59e0b' },
  INTERVAL_ACTIVE: { label: t('wb.active'), color: '#3b82f6' },
  INTERVAL_REST: { label: t('wb.rest'), color: '#22c55e' },
  INTERVAL_RECOVERY: { label: t('wb.recovery'), color: '#22c55e' },
  INTERVAL_COOLDOWN: { label: t('wb.cooldown'), color: '#a78bfa' },
}

const intervalBlocks = computed(() => props.blocks?.filter(b => b.type?.startsWith('INTERVAL_')) ?? [])
const distanceSplits = computed(() => (props.sport === 'cycling' ? splitSamples(props.samples, 10) : []))
const kmSplits = computed(() => (props.sport === 'running' ? splitSamples(props.samples, 1) : []))
const tab = ref<'blocks' | 'km'>('blocks')
const partials = computed(() => (distanceSplits.value.length ? distanceSplits.value : kmSplits.value.length ? kmSplits.value : props.laps))

const distanceLabel = (distance: number) =>
  props.sport === 'swimming' ? `${Math.round(distance * 1000)} m` : `${distance.toLocaleString(dateTag(), { maximumFractionDigits: 3 })} km`

// Garmin's workout steps run in the same order as the interval blocks; if the counts differ we can't pair them reliably.
const targetFor = computed(() => {
  const list = props.targets ?? []
  const paired = list.length === intervalBlocks.value.length
  return (index: number) => (paired ? list[index] : undefined)
})

type Verdict = 'ok' | 'slow' | 'fast' | 'low' | 'high'
function evaluate(block: WorkoutBlock, target: WorkoutTarget | undefined) {
  if (!target?.type || target.low == null || target.high == null) return null
  const { type, low, high } = target
  const actual = type === 'pace' ? block.avgPace : type === 'power' ? block.avgPower : block.avgHR
  if (actual == null) return null
  const text = type === 'pace'
    ? `${formatPace(low)} – ${formatPace(high)}`
    : `${low}–${high} ${type === 'power' ? 'W' : 'bpm'}`
  let verdict: Verdict = 'ok'
  if (actual < low) verdict = type === 'pace' ? 'fast' : 'low'
  else if (actual > high) verdict = type === 'pace' ? 'slow' : 'high'
  const diff = Math.round(actual < low ? low - actual : actual > high ? actual - high : 0)
  return { text, verdict, diff: type === 'pace' ? `${diff}s/km` : `${diff}` }
}
const VERDICT_CLASS: Record<Verdict, string> = {
  ok: 'text-emerald-400', fast: 'text-sky-400', low: 'text-amber-400', slow: 'text-amber-400', high: 'text-sky-400',
}

function blockLaps(block: WorkoutBlock) {
  return block.lapIndexes.flatMap(i => { const lap = props.laps.find(l => l.index === i); return lap ? [lap] : [] })
}
</script>

<template>
  <section v-if="!intervalBlocks.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
    <h2 class="text-xs text-slate-500 uppercase tracking-wider mb-3">{{ distanceSplits.length ? t('wb.split10') : kmSplits.length ? t('wb.tabKm') : t('wb.splitsByDist') }}</h2>
    <PartialsTable v-if="partials.length > 0" :laps="partials" :sport="sport" />
    <p v-else class="text-sm text-slate-500">
      {{ blocks ? t('wb.noDistSplits') : t('wb.syncForSplits') }}
    </p>
  </section>

  <section v-else class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
    <div v-if="kmSplits.length" role="tablist" class="flex gap-1 mb-3 border-b border-slate-700/50">
      <button
        v-for="item in [{ id: 'blocks', label: `${t('wb.tabBlocks')} · ${intervalBlocks.length}` }, { id: 'km', label: t('wb.tabKm') }] as const" :key="item.id"
        type="button" role="tab" :aria-selected="tab === item.id"
        class="px-3 py-2 text-xs uppercase tracking-wider -mb-px border-b-2 transition-colors"
        :class="tab === item.id ? 'border-primary text-slate-100' : 'border-transparent text-slate-500 hover:text-slate-300'"
        @click="tab = item.id"
      >{{ item.label }}</button>
    </div>
    <h2 v-else class="text-xs text-slate-500 uppercase tracking-wider mb-3">{{ t('wb.tabBlocks') }} · {{ intervalBlocks.length }}</h2>
    <PartialsTable v-if="kmSplits.length && tab === 'km'" :laps="kmSplits" :sport="sport" />
    <div v-else class="space-y-2">
      <details
        v-for="(block, index) in intervalBlocks" :key="block.index" class="group bg-slate-800/60 border border-slate-700/50 rounded-xl overflow-hidden"
        :style="{ borderLeftColor: BLOCK_STYLES[block.type ?? '']?.color ?? '#94a3b8', borderLeftWidth: '3px' }"
      >
        <summary class="cursor-pointer list-none flex flex-wrap items-center gap-x-5 gap-y-2 px-4 py-3">
          <span class="text-slate-500 group-open:rotate-90 transition-transform" aria-hidden="true">›</span>
          <div class="flex-1 min-w-32">
            <div class="text-sm font-semibold" :style="{ color: BLOCK_STYLES[block.type ?? '']?.color ?? '#94a3b8' }">
              {{ index + 1 }}. {{ BLOCK_STYLES[block.type ?? '']?.label ?? block.type ?? t('wb.unclassified') }}
            </div>
          </div>
          <div class="text-right">
            <div class="text-sm font-semibold tabular-nums text-slate-200">{{ formatDuration(block.duration) }}</div>
            <div class="text-xs text-slate-500">{{ distanceLabel(block.distance) }}</div>
          </div>
          <div v-if="sport === 'running' && block.avgPace != null" class="text-sm tabular-nums text-slate-300">{{ formatPace(block.avgPace) }}</div>
          <div v-if="sport === 'cycling' && block.avgSpeed != null" class="text-sm tabular-nums text-slate-300">{{ block.avgSpeed }} km/h</div>
          <div v-if="sport === 'cycling' && block.avgPower != null" class="text-sm tabular-nums text-slate-300">{{ block.avgPower }} W</div>
          <div v-if="block.avgHR != null" class="text-xs text-slate-400">{{ block.avgHR }} bpm</div>
          <template v-for="ev in [evaluate(block, targetFor(index))]" :key="ev?.text">
            <div v-if="ev" class="basis-full pl-5 text-xs tabular-nums flex flex-wrap gap-x-2">
              <span class="text-slate-500">{{ t('wb.target') }}: {{ ev.text }}</span>
              <span :class="VERDICT_CLASS[ev.verdict]">
                {{ ev.verdict === 'ok' ? '✓ ' + t('wb.onTarget') : `${t('wb.' + ev.verdict)} (${ev.diff})` }}
              </span>
            </div>
          </template>
        </summary>
        <div class="border-t border-slate-700/50 px-4 py-3 overflow-x-auto">
          <p v-if="blockLaps(block).length !== block.lapIndexes.length" class="text-xs text-amber-400">{{ t('wb.missing') }}</p>
          <PartialsTable v-else :laps="blockLaps(block)" :sport="sport" />
        </div>
      </details>
    </div>
  </section>
</template>
