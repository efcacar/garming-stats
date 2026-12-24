<script setup lang="ts">
import { computed, nextTick, onMounted, ref, useTemplateRef } from 'vue'
import { useRouter } from 'vue-router'
import { t, dateTag } from '../i18n'
import { useActivityStore } from '../stores/activity'
import { useToastStore } from '../stores/toast'
import { useWrapped } from '../composables/useWrapped'
import { wrappedYear } from '../utils/wrappedSeason'
import { formatPace, sportIcon, sportColor, sportLabel } from '../utils/formatters'
import WrappedNumber from '../components/WrappedNumber.vue'

type Kind = 'intro' | 'totals' | 'distance' | 'sports' | 'elevation' | 'months' | 'week' | 'habits' | 'streak' | 'longest' | 'heart' | 'vo2' | 'running' | 'cycling' | 'sleep' | 'body' | 'vs' | 'outro'

const router = useRouter()
const toast = useToastStore()
const store = useActivityStore()
const year = wrappedYear()
const w = useWrapped(year)

const dialog = useTemplateRef<HTMLDialogElement>('dialog')
const index = ref(0)
const direction = ref<'next' | 'prev'>('next')

const slides = computed<Kind[]>(() => {
  const d = w.value
  if (!d) return []
  const list: (Kind | false)[] = [
    'intro', 'totals', d.km >= 1 && 'distance', d.bySport.length > 0 && 'sports', d.elevation >= 100 && 'elevation', 'months', 'week', 'habits',
    d.streak >= 2 && 'streak', 'longest', !!d.heart && 'heart', !!d.vo2max && 'vo2', !!d.running && 'running', !!d.cycling && 'cycling',
    !!d.sleep && 'sleep', !!d.body && 'body', !!d.prev && 'vs', 'outro',
  ]
  return list.filter((k): k is Kind => !!k)
})
const kind = computed(() => slides.value[index.value])
const last = computed(() => index.value === slides.value.length - 1)

const GRADIENTS = [
  ['#4c1d95', '#be185d'], ['#0f766e', '#1d4ed8'], ['#b45309', '#be123c'], ['#1d4ed8', '#7c3aed'],
  ['#166534', '#0e7490'], ['#9d174d', '#7c2d12'], ['#0e7490', '#4338ca'], ['#7c2d12', '#a21caf'],
]
const background = computed(() => { const [a, b] = GRADIENTS[index.value % GRADIENTS.length]; return `linear-gradient(160deg, ${a}, ${b})` })

function go(to: number) {
  if (to < 0 || to >= slides.value.length || to === index.value) return
  direction.value = to > index.value ? 'next' : 'prev'
  index.value = to
}
const next = () => go(index.value + 1)
const prev = () => go(index.value - 1)

function close() { dialog.value?.close() }
function onClosed() { router.replace('/') }

function onKey(e: KeyboardEvent) {
  if (e.key === 'ArrowRight') { e.preventDefault(); next() }
  else if (e.key === 'ArrowLeft') { e.preventDefault(); prev() }
}

// Tap on the left third goes back, anywhere else forward; a horizontal swipe does the same.
let startX = 0
let swiped = false
function onPointerDown(e: PointerEvent) { startX = e.clientX; swiped = false }
function onPointerUp(e: PointerEvent) {
  const dx = e.clientX - startX
  if (Math.abs(dx) > 50) { swiped = true; dx < 0 ? next() : prev() }
}
function onTap(e: MouseEvent) {
  if (swiped) { swiped = false; return }
  if ((e.target as HTMLElement).closest('button, a')) return
  const box = (e.currentTarget as HTMLElement).getBoundingClientRect()
  e.clientX - box.left < box.width / 3 ? prev() : next()
}

onMounted(async () => {
  await nextTick()
  if (!dialog.value?.open) dialog.value?.showModal()
})

// ---- formatting ------------------------------------------------------------------------------------------------------
const num = (n: number, d = 0) => n.toLocaleString(dateTag(), { minimumFractionDigits: d, maximumFractionDigits: d })
const day = (iso: string) => new Date(+iso.slice(0, 4), +iso.slice(5, 7) - 1, +iso.slice(8, 10)).toLocaleDateString(dateTag(), { day: 'numeric', month: 'long' })
const monthName = (m: number) => new Date(year, m, 1).toLocaleDateString(dateTag(), { month: 'long' })
const monthInitial = (m: number) => new Date(year, m, 1).toLocaleDateString(dateTag(), { month: 'narrow' })
const weekday = (i: number) => new Date(2024, 0, 1 + i).toLocaleDateString(dateTag(), { weekday: 'long' })
const hm = (seconds: number) => `${Math.floor(seconds / 3600)} h ${String(Math.round((seconds % 3600) / 60)).padStart(2, '0')} min`
const delta = (now: number, before: number) => (before > 0 ? Math.round(((now - before) / before) * 100) : null)
const signed = (n: number) => `${n > 0 ? '+' : ''}${num(n)}%`

const maxMonth = computed(() => Math.max(...(w.value?.monthHours ?? [1]), 0.0001))
const summaryText = computed(() => {
  const d = w.value
  if (!d) return ''
  return [
    `${t('wr.title', { year })}`,
    `${num(d.count)} ${t('wr.totals.activities')} · ${num(d.hours, 0)} h · ${num(d.km, 0)} km`,
    d.elevation >= 100 ? `${num(d.elevation)} m ${t('wr.elevation.unit')}` : '',
    `${t('wr.week.kicker')}: ${num(d.bestWeek.hours, 1)} h`,
    `${t('wr.streak.kicker')}: ${d.streak} ${t('wr.streak.unit')}`,
    `${t('wr.sports.kicker')}: ${sportLabel(d.topSport.sport)}`,
  ].filter(Boolean).join('\n')
})
async function copySummary() {
  try { await navigator.clipboard.writeText(summaryText.value); toast.ok(t('wr.outro.copied')) } catch { toast.error(t('wr.outro.copyFailed')) }
}
</script>

<template>
  <dialog
    ref="dialog" aria-labelledby="wr-title" class="wr-dialog" @close="onClosed" @keydown="onKey"
  >
    <h1 id="wr-title" class="sr-only">{{ t('wr.title', { year }) }}</h1>

    <div v-if="store.loading && !w" class="wr-stage" style="background: linear-gradient(160deg, #1e293b, #0f172a)">
      <p class="m-auto text-slate-300">{{ t('common.loading') }}</p>
      <button type="button" class="wr-close" :aria-label="t('wr.close')" @click="close">✕</button>
    </div>

    <div v-else-if="!w" class="wr-stage text-center" style="background: linear-gradient(160deg, #1e293b, #0f172a)">
      <p class="m-auto px-8 text-lg text-slate-200">{{ t('wr.empty', { year }) }}</p>
      <button type="button" class="wr-close" :aria-label="t('wr.close')" autofocus @click="close">✕</button>
    </div>

    <div v-else class="wr-stage" :style="{ background }" @pointerdown="onPointerDown" @pointerup="onPointerUp" @click="onTap">
      <!-- progress -->
      <ol class="wr-progress" :aria-label="t('wr.progress')">
        <li v-for="(_, i) in slides" :key="i">
          <button type="button" :aria-label="t('wr.goTo', { n: i + 1 })" :aria-current="i === index ? 'step' : undefined" @click="go(i)">
            <span :class="{ on: i <= index }" />
          </button>
        </li>
      </ol>
      <button type="button" class="wr-close" :aria-label="t('wr.close')" @click="close">✕</button>

      <section :key="index" class="wr-slide" :class="direction" aria-live="polite">
        <template v-if="kind === 'intro'">
          <p class="wr-kicker">{{ t('wr.intro.kicker') }}</p>
          <p class="wr-hero wr-giant">{{ year }}</p>
          <p class="wr-sub">{{ t('wr.intro.sub') }}</p>
          <p class="wr-hint">{{ t('wr.intro.start') }}</p>
        </template>

        <template v-else-if="kind === 'totals'">
          <p class="wr-kicker">{{ t('wr.totals.kicker') }}</p>
          <p class="wr-hero"><WrappedNumber :value="w.count" /></p>
          <p class="wr-sub">{{ t('wr.totals.activities') }}</p>
          <dl class="wr-facts">
            <div><dt>{{ t('wr.totals.hours') }}</dt><dd><WrappedNumber :value="w.hours" :decimals="0" /></dd></div>
            <div><dt>{{ t('wr.totals.days') }}</dt><dd><WrappedNumber :value="w.activeDays" /></dd></div>
            <div v-if="w.calories > 0"><dt>{{ t('wr.totals.calories') }}</dt><dd><WrappedNumber :value="w.calories" /></dd></div>
          </dl>
          <p class="wr-note">{{ t('wr.totals.daysPct', { pct: w.daysPct }) }}</p>
          <p class="wr-pill">{{ t('wr.totals.perWeek', { n: num(w.perWeek.count, 1), h: num(w.perWeek.hours, 1) }) }}</p>
        </template>

        <template v-else-if="kind === 'distance'">
          <p class="wr-kicker">{{ t('wr.distance.kicker') }}</p>
          <p class="wr-hero"><WrappedNumber :value="w.km" /> <span class="wr-unit">km</span></p>
          <p class="wr-sub">{{ t('wr.distance.earth', { pct: num(w.earthPct, w.earthPct < 10 ? 1 : 0) }) }}</p>
          <p v-if="w.marathons >= 1" class="wr-note">{{ t('wr.distance.marathons', { n: num(w.marathons, 1) }) }}</p>
        </template>

        <template v-else-if="kind === 'sports'">
          <p class="wr-kicker">{{ t('wr.sports.kicker') }}</p>
          <p class="wr-emoji" aria-hidden="true">{{ sportIcon(w.topSport.sport) }}</p>
          <p class="wr-hero wr-medium">{{ sportLabel(w.topSport.sport) }}</p>
          <p class="wr-sub">{{ t('wr.sports.share', { pct: Math.round(w.topSport.share * 100), time: hm(w.topSport.seconds) }) }}</p>
          <ul class="wr-bars">
            <li v-for="s in w.bySport.slice(0, 4)" :key="s.sport">
              <span class="label">{{ sportIcon(s.sport) }} {{ sportLabel(s.sport) }}<small>{{ t('wr.sports.detail', { n: s.count, h: num(s.seconds / 3600, 0), km: num(s.km, 0) }) }}</small></span>
              <span class="track"><span class="fill" :style="{ width: Math.max(4, s.share * 100) + '%', background: sportColor(s.sport) }" /></span>
              <span class="value">{{ Math.round(s.share * 100) }}%</span>
            </li>
          </ul>
        </template>

        <template v-else-if="kind === 'elevation'">
          <p class="wr-kicker">{{ t('wr.elevation.kicker') }}</p>
          <p class="wr-hero"><WrappedNumber :value="w.elevation" /> <span class="wr-unit">{{ t('wr.elevation.unit') }}</span></p>
          <p class="wr-sub">{{ t('wr.elevation.everest', { n: num(w.everests, w.everests < 10 ? 1 : 0) }) }}</p>
        </template>

        <template v-else-if="kind === 'months'">
          <p class="wr-kicker">{{ t('wr.months.kicker') }}</p>
          <p class="wr-hero wr-medium capitalize">{{ monthName(w.bestMonth) }}</p>
          <p class="wr-sub">{{ t('wr.months.hours', { h: num(w.bestMonthHours, 0) }) }}</p>
          <div class="wr-months" role="img" :aria-label="t('wr.months.chart')">
            <div v-for="(h, m) in w.monthHours" :key="m" class="col" :class="{ best: m === w.bestMonth }">
              <span class="bar" :style="{ height: Math.max(3, (h / maxMonth) * 100) + '%' }" />
              <span class="lbl" aria-hidden="true">{{ monthInitial(m) }}</span>
            </div>
          </div>
        </template>

        <template v-else-if="kind === 'habits'">
          <p class="wr-kicker">{{ t('wr.habits.kicker') }}</p>
          <p class="wr-hero wr-medium capitalize">{{ weekday(w.favWeekday) }}</p>
          <p class="wr-sub">{{ t('wr.habits.day') }}</p>
          <p class="wr-pill">{{ t('wr.habits.' + w.favTime, { pct: w.favTimePct }) }}</p>
        </template>

        <template v-else-if="kind === 'streak'">
          <p class="wr-kicker">{{ t('wr.streak.kicker') }}</p>
          <p class="wr-hero"><WrappedNumber :value="w.streak" /></p>
          <p class="wr-sub">{{ t('wr.streak.unit') }}</p>
          <p class="wr-note">{{ day(w.streakFrom) }} – {{ day(w.streakTo) }}</p>
        </template>

        <template v-else-if="kind === 'longest'">
          <p class="wr-kicker">{{ t('wr.longest.kicker') }}</p>
          <p class="wr-emoji" aria-hidden="true">{{ sportIcon(w.longest.sport) }}</p>
          <p class="wr-hero wr-medium">{{ hm(w.longest.duration) }}</p>
          <p class="wr-sub">{{ w.longest.title }}</p>
          <p class="wr-note">{{ day(w.longest.startTime.slice(0, 10)) }}<template v-if="w.longest.distance > 0"> · {{ num(w.longest.distance, 1) }} km</template></p>
          <p v-if="w.climb.elevationGain >= 100" class="wr-pill">{{ t('wr.longest.climb', { m: num(w.climb.elevationGain), date: day(w.climb.startTime.slice(0, 10)) }) }}</p>
        </template>

        <template v-else-if="kind === 'week'">
          <p class="wr-kicker">{{ t('wr.week.kicker') }}</p>
          <p class="wr-hero wr-medium">{{ num(w.bestWeek.hours, 1) }} h</p>
          <p class="wr-sub">{{ day(w.bestWeek.from) }} – {{ day(w.bestWeek.to) }}</p>
          <p class="wr-note">{{ t('wr.week.detail', { n: w.bestWeek.count, km: num(w.bestWeek.km, 0) }) }}</p>
        </template>

        <template v-else-if="kind === 'heart' && w.heart">
          <p class="wr-kicker">{{ t('wr.heart.kicker') }}</p>
          <p class="wr-hero"><WrappedNumber :value="w.heart.avg" /> <span class="wr-unit">bpm</span></p>
          <p class="wr-sub">{{ t('wr.heart.avg') }}</p>
          <p v-if="w.heart.max" class="wr-pill">{{ t('wr.heart.max', { bpm: w.heart.max.bpm, date: day(w.heart.max.date) }) }}</p>
          <p v-if="w.heart.max" class="wr-note">{{ w.heart.max.title }}</p>
        </template>

        <template v-else-if="kind === 'vo2' && w.vo2max">
          <p class="wr-kicker">{{ t('wr.vo2.kicker') }}</p>
          <p class="wr-hero"><WrappedNumber :value="w.vo2max.last" :decimals="w.vo2max.last % 1 ? 1 : 0" /></p>
          <p class="wr-sub">{{ t('wr.vo2.from', { v: num(w.vo2max.first, w.vo2max.first % 1 ? 1 : 0) }) }}</p>
          <p class="wr-pill">{{ w.vo2max.last >= w.vo2max.first ? t('wr.vo2.up', { d: num(w.vo2max.last - w.vo2max.first, 1) }) : t('wr.vo2.down', { d: num(w.vo2max.first - w.vo2max.last, 1) }) }}</p>
        </template>

        <template v-else-if="kind === 'running' && w.running">
          <p class="wr-kicker">{{ t('wr.running.kicker') }}</p>
          <p class="wr-hero"><WrappedNumber :value="w.running.km" /> <span class="wr-unit">km</span></p>
          <p class="wr-sub">{{ t('wr.running.count', { n: w.running.count }) }}</p>
          <dl class="wr-facts">
            <div v-if="w.running.pace"><dt>{{ t('wr.running.pace') }}</dt><dd>{{ formatPace(w.running.pace) }}</dd></div>
            <div v-if="w.running.fastest"><dt>{{ t('wr.running.fastest') }}</dt><dd>{{ formatPace(w.running.fastest.avgPace) }}</dd></div>
          </dl>
          <p v-if="w.running.fastest" class="wr-note">{{ w.running.fastest.title }} · {{ day(w.running.fastest.startTime.slice(0, 10)) }}</p>
          <p class="wr-pill">{{ t('wr.running.longest', { km: num(w.running.longest.distance, 1), date: day(w.running.longest.startTime.slice(0, 10)) }) }}</p>
          <p v-if="w.running.tenK > 0" class="wr-note">{{ t('wr.running.tenK', { n: w.running.tenK }) }}</p>
        </template>

        <template v-else-if="kind === 'cycling' && w.cycling">
          <p class="wr-kicker">{{ t('wr.cycling.kicker') }}</p>
          <p class="wr-hero"><WrappedNumber :value="w.cycling.km" /> <span class="wr-unit">km</span></p>
          <p class="wr-sub">{{ t('wr.running.count', { n: w.cycling.count }) }}</p>
          <dl v-if="w.cycling.speed" class="wr-facts">
            <div><dt>{{ t('wr.cycling.speed') }}</dt><dd>{{ num(w.cycling.speed, 1) }} km/h</dd></div>
          </dl>
        </template>

        <template v-else-if="kind === 'sleep' && w.sleep">
          <p class="wr-kicker">{{ t('wr.sleep.kicker') }}</p>
          <p class="wr-hero wr-medium">{{ hm(w.sleep.hours * 3600) }}</p>
          <p class="wr-sub">{{ t('wr.sleep.avg', { n: w.sleep.nights }) }}</p>
          <dl class="wr-facts">
            <div v-if="w.sleep.score"><dt>{{ t('wr.sleep.score') }}</dt><dd>{{ w.sleep.score }}</dd></div>
            <div v-if="w.sleep.restingHR"><dt>{{ t('wr.sleep.resting') }}</dt><dd>{{ w.sleep.restingHR }} bpm</dd></div>
          </dl>
          <p v-if="w.sleep.best" class="wr-note">{{ t('wr.sleep.best', { score: w.sleep.best.score, date: day(w.sleep.best.date) }) }}</p>
        </template>

        <template v-else-if="kind === 'body' && w.body">
          <p class="wr-kicker">{{ t('wr.body.kicker') }}</p>
          <p class="wr-hero wr-medium">{{ num(w.body.last, 1) }} kg</p>
          <p class="wr-sub">{{ t('wr.body.from', { v: num(w.body.first, 1) }) }}</p>
          <p class="wr-pill">{{ (w.body.last - w.body.first) > 0 ? '+' : '' }}{{ num(w.body.last - w.body.first, 1) }} kg</p>
        </template>

        <template v-else-if="kind === 'vs' && w.prev">
          <p class="wr-kicker">{{ t('wr.vs.kicker', { year: w.prev.year }) }}</p>
          <p v-if="delta(w.km, w.prev.km) != null" class="wr-hero">{{ signed(delta(w.km, w.prev.km)!) }}</p>
          <p class="wr-sub">{{ t('wr.vs.km') }}</p>
          <dl class="wr-facts">
            <div v-if="delta(w.hours, w.prev.hours) != null"><dt>{{ t('wr.vs.hours') }}</dt><dd>{{ signed(delta(w.hours, w.prev.hours)!) }}</dd></div>
            <div v-if="delta(w.count, w.prev.count) != null"><dt>{{ t('wr.vs.count') }}</dt><dd>{{ signed(delta(w.count, w.prev.count)!) }}</dd></div>
          </dl>
        </template>

        <template v-else-if="kind === 'outro'">
          <p class="wr-kicker">{{ t('wr.outro.kicker') }}</p>
          <p class="wr-hero wr-medium">{{ t('wr.outro.title') }}</p>
          <dl class="wr-facts">
            <div><dt>{{ t('wr.totals.activities') }}</dt><dd>{{ num(w.count) }}</dd></div>
            <div><dt>km</dt><dd>{{ num(w.km) }}</dd></div>
            <div><dt>h</dt><dd>{{ num(w.hours) }}</dd></div>
          </dl>
          <div class="wr-actions">
            <button type="button" @click="copySummary">{{ t('wr.outro.copy') }}</button>
            <button type="button" @click="go(0)">{{ t('wr.outro.again') }}</button>
            <button type="button" @click="close">{{ t('wr.outro.exit') }}</button>
          </div>
        </template>
      </section>

      <nav class="wr-nav" :aria-label="t('wr.progress')">
        <button type="button" :disabled="index === 0" :aria-label="t('wr.prev')" @click="prev">‹</button>
        <span class="tabular-nums" aria-hidden="true">{{ index + 1 }} / {{ slides.length }}</span>
        <button type="button" :disabled="last" :aria-label="t('wr.next')" autofocus @click="next">›</button>
      </nav>
    </div>
  </dialog>
</template>

<style scoped>
.wr-dialog { position: fixed; inset: 0; width: 100%; height: 100%; max-width: none; max-height: none; margin: 0; padding: 0; border: 0; background: #0f172a; color: #fff; overflow: hidden; overscroll-behavior: contain; }
.wr-dialog:not([open]) { display: none; }
.wr-dialog::backdrop { background: #0f172a; overflow: hidden; overscroll-behavior: contain; }
.wr-stage { position: relative; display: flex; flex-direction: column; width: 100%; height: 100%; padding: max(1rem, env(safe-area-inset-top)) 1.25rem max(1rem, env(safe-area-inset-bottom)); cursor: pointer; user-select: none; -webkit-user-select: none; touch-action: pan-y; }
.wr-close { position: absolute; top: max(2rem, calc(env(safe-area-inset-top) + 1.25rem)); right: 1rem; z-index: 2; width: 2.5rem; height: 2.5rem; border-radius: 9999px; background: rgb(0 0 0 / .25); font-size: 1.1rem; line-height: 1; }
.wr-close:hover { background: rgb(0 0 0 / .4); }
.wr-progress { display: flex; gap: .25rem; list-style: none; margin: 0; padding: 0; z-index: 1; }
.wr-progress li { flex: 1; }
.wr-progress button { width: 100%; padding: .6rem 0; }
.wr-progress span { display: block; height: .25rem; border-radius: 9999px; background: rgb(255 255 255 / .3); }
.wr-progress span.on { background: #fff; }

.wr-slide { flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: .75rem; max-width: 36rem; width: 100%; margin: 0 auto; text-align: center; min-height: 0; }
.wr-kicker { font-size: .8rem; letter-spacing: .18em; text-transform: uppercase; opacity: .8; }
.wr-hero { font-size: clamp(3.5rem, 18vw, 7rem); line-height: 1; font-weight: 900; letter-spacing: -.03em; }
.wr-giant { font-size: clamp(5rem, 28vw, 11rem); }
.wr-medium { font-size: clamp(2.25rem, 11vw, 4.5rem); line-height: 1.05; }
.wr-unit { font-size: .3em; font-weight: 700; letter-spacing: 0; opacity: .85; }
.wr-emoji { font-size: clamp(3rem, 14vw, 5rem); line-height: 1; }
.wr-sub { font-size: clamp(1.05rem, 4.2vw, 1.4rem); font-weight: 600; text-wrap: balance; }
.wr-note { font-size: .95rem; opacity: .8; text-wrap: balance; }
.wr-hint { margin-top: 1.5rem; font-size: .85rem; opacity: .7; }
.wr-pill { margin-top: .5rem; padding: .5rem 1rem; border-radius: 9999px; background: rgb(0 0 0 / .25); font-weight: 600; text-wrap: balance; }
.wr-facts { display: flex; flex-wrap: wrap; justify-content: center; gap: 1rem 2rem; margin-top: .75rem; }
.wr-facts dt { font-size: .75rem; letter-spacing: .1em; text-transform: uppercase; opacity: .75; }
.wr-facts dd { font-size: 1.9rem; font-weight: 800; font-variant-numeric: tabular-nums; }

.wr-bars { width: 100%; display: grid; gap: .6rem; margin-top: 1rem; list-style: none; padding: 0; }
.wr-bars li { display: grid; grid-template-columns: 8.5rem 1fr 2.75rem; align-items: center; gap: .6rem; text-align: left; font-size: .9rem; }
.wr-bars .label small { display: block; font-size: .7rem; opacity: .7; }
.wr-bars .track { height: .6rem; border-radius: 9999px; background: rgb(255 255 255 / .2); overflow: hidden; }
.wr-bars .fill { display: block; height: 100%; border-radius: 9999px; transform-origin: left; }
.wr-bars .value { text-align: right; font-variant-numeric: tabular-nums; opacity: .85; }

.wr-months { display: flex; align-items: flex-end; gap: .35rem; width: 100%; height: 9rem; margin-top: 1rem; }
.wr-months .col { flex: 1; height: 100%; display: flex; flex-direction: column; justify-content: flex-end; align-items: center; gap: .3rem; }
.wr-months .bar { display: block; width: 100%; border-radius: .25rem .25rem 0 0; background: rgb(255 255 255 / .35); transform-origin: bottom; }
.wr-months .best .bar { background: #fff; }
.wr-months .lbl { font-size: .7rem; text-transform: uppercase; opacity: .75; }

.wr-actions { display: flex; flex-wrap: wrap; justify-content: center; gap: .6rem; margin-top: 1.25rem; }
.wr-actions button { padding: .65rem 1.1rem; border-radius: 9999px; background: rgb(255 255 255 / .18); font-weight: 600; font-size: .9rem; }
.wr-actions button:first-child { background: #fff; color: #111827; }
.wr-actions button:hover { filter: brightness(1.1); }

.wr-nav { display: flex; align-items: center; justify-content: center; gap: 1.25rem; font-size: .85rem; opacity: .9; }
.wr-nav button { width: 2.75rem; height: 2.75rem; border-radius: 9999px; background: rgb(0 0 0 / .25); font-size: 1.5rem; line-height: 1; }
.wr-nav button:disabled { opacity: .3; cursor: default; }
.wr-stage button:focus-visible { outline: 3px solid #fff; outline-offset: 2px; }

@keyframes wr-in-next { from { opacity: 0; translate: 2rem 0; } }
@keyframes wr-in-prev { from { opacity: 0; translate: -2rem 0; } }
@keyframes wr-rise { from { opacity: 0; translate: 0 1rem; } }
@keyframes wr-grow-x { from { scale: 0 1; } }
@keyframes wr-grow-y { from { scale: 1 0; } }
@media (prefers-reduced-motion: no-preference) {
  .wr-slide.next { animation: wr-in-next .35s ease-out; }
  .wr-slide.prev { animation: wr-in-prev .35s ease-out; }
  .wr-slide > * { animation: wr-rise .5s ease-out backwards; }
  .wr-slide > :nth-child(2) { animation-delay: .08s; }
  .wr-slide > :nth-child(3) { animation-delay: .16s; }
  .wr-slide > :nth-child(4) { animation-delay: .24s; }
  .wr-slide > :nth-child(5) { animation-delay: .32s; }
  .wr-bars .fill { animation: wr-grow-x .8s .3s ease-out backwards; }
  .wr-months .bar { animation: wr-grow-y .7s ease-out backwards; }
}
</style>
