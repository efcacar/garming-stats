<script setup lang="ts">
import { computed } from 'vue'
import type { ActivitySample, Lap, Sport, WorkoutBlock } from '../types/garmin'
import { formatDuration, formatPace } from '../utils/formatters'
import { cyclingDistanceSplits } from '../utils/distanceSplits'
import PartialsTable from './PartialsTable.vue'

const props = defineProps<{ blocks: WorkoutBlock[] | undefined; laps: Lap[]; sport: Sport; samples?: ActivitySample[] }>()

const BLOCK_STYLES: Record<string, { label: string; color: string }> = {
  INTERVAL_WARMUP: { label: 'Calentamiento', color: '#f59e0b' },
  INTERVAL_ACTIVE: { label: 'Activo', color: '#3b82f6' },
  INTERVAL_REST: { label: 'Descanso', color: '#22c55e' },
  INTERVAL_RECOVERY: { label: 'Recuperación', color: '#22c55e' },
  INTERVAL_COOLDOWN: { label: 'Enfriamiento', color: '#a78bfa' },
}

const intervalBlocks = computed(() => props.blocks?.filter(b => b.type?.startsWith('INTERVAL_')) ?? [])
const distanceSplits = computed(() => (props.sport === 'cycling' ? cyclingDistanceSplits(props.samples) : []))
const partials = computed(() => (distanceSplits.value.length ? distanceSplits.value : props.laps))

const distanceLabel = (distance: number) =>
  props.sport === 'swimming' ? `${Math.round(distance * 1000)} m` : `${distance.toLocaleString('es-ES', { maximumFractionDigits: 3 })} km`

function blockLaps(block: WorkoutBlock) {
  return block.lapIndexes.flatMap(i => { const lap = props.laps.find(l => l.index === i); return lap ? [lap] : [] })
}
</script>

<template>
  <section v-if="!intervalBlocks.length" class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
    <h2 class="text-xs text-slate-500 uppercase tracking-wider mb-3">{{ distanceSplits.length ? 'Parciales de 10 km' : 'Parciales por distancia' }}</h2>
    <PartialsTable v-if="partials.length > 0" :laps="partials" :sport="sport" />
    <p v-else class="text-sm text-slate-500">
      {{ blocks ? 'Garmin no proporciona parciales de distancia para esta actividad.' : 'Sincroniza para cargar los parciales originales de Garmin.' }}
    </p>
  </section>

  <section v-else class="bg-slate-800/60 border border-slate-700/50 rounded-xl p-4">
    <h2 class="text-xs text-slate-500 uppercase tracking-wider mb-3">Tramos de entrenamiento · {{ intervalBlocks.length }}</h2>
    <div class="space-y-2">
      <details
        v-for="(block, index) in intervalBlocks" :key="block.index" class="group bg-slate-800/60 border border-slate-700/50 rounded-xl overflow-hidden"
        :style="{ borderLeftColor: BLOCK_STYLES[block.type ?? '']?.color ?? '#94a3b8', borderLeftWidth: '3px' }"
      >
        <summary class="cursor-pointer list-none flex flex-wrap items-center gap-x-5 gap-y-2 px-4 py-3">
          <span class="text-slate-500 group-open:rotate-90 transition-transform" aria-hidden="true">›</span>
          <div class="flex-1 min-w-32">
            <div class="text-sm font-semibold" :style="{ color: BLOCK_STYLES[block.type ?? '']?.color ?? '#94a3b8' }">
              {{ index + 1 }}. {{ BLOCK_STYLES[block.type ?? '']?.label ?? block.type ?? 'Sin clasificación' }}
            </div>
          </div>
          <div class="text-right">
            <div class="text-sm font-semibold tabular-nums text-slate-200">{{ formatDuration(block.duration) }}</div>
            <div class="text-xs text-slate-500">{{ distanceLabel(block.distance) }}</div>
          </div>
          <div v-if="sport === 'running' && block.avgPace != null" class="text-sm tabular-nums text-slate-300">{{ formatPace(block.avgPace) }}</div>
          <div v-if="sport === 'cycling' && block.avgSpeed != null" class="text-sm tabular-nums text-slate-300">{{ block.avgSpeed }} km/h</div>
          <div v-if="block.avgHR != null" class="text-xs text-slate-400">{{ block.avgHR }} bpm</div>
        </summary>
        <div class="border-t border-slate-700/50 px-4 py-3 overflow-x-auto">
          <p v-if="blockLaps(block).length !== block.lapIndexes.length" class="text-xs text-amber-400">Faltan parciales de este bloque. Vuelve a sincronizar la actividad.</p>
          <PartialsTable v-else :laps="blockLaps(block)" :sport="sport" />
        </div>
      </details>
    </div>
  </section>
</template>
