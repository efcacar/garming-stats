import { computed, onUnmounted, ref, toValue, watch, type MaybeRefOrGetter } from 'vue'
import type { ActivitySample } from '../types/garmin'

export default function useActivityPlayback(samplesSource: MaybeRefOrGetter<ActivitySample[] | undefined>) {
  const playing = ref(false)
  const time = ref<number | null>(null)
  const speed = ref(60)
  let timeRef: number | null = null
  let frame = 0

  const samples = computed(() => toValue(samplesSource))
  const start = computed(() => samples.value?.[0]?.time ?? 0)
  const end = computed(() => samples.value?.[samples.value.length - 1]?.time ?? start.value)
  const available = computed(() => (samples.value?.length ?? 0) > 1 && end.value > start.value)

  watch(samples, () => {
    playing.value = false
    time.value = null
    timeRef = null
  })

  function stopFrame() { cancelAnimationFrame(frame) }

  watch([playing, available, start, end, speed], () => {
    stopFrame()
    if (!playing.value || !available.value) return
    let previous: number | undefined
    const tick = (now: number) => {
      if (previous != null) {
        const next = Math.min(end.value, (timeRef ?? start.value) + ((now - previous) / 1000) * speed.value)
        timeRef = next
        time.value = next
        if (next >= end.value) { playing.value = false; return }
      }
      previous = now
      frame = requestAnimationFrame(tick)
    }
    frame = requestAnimationFrame(tick)
  })
  onUnmounted(stopFrame)

  const index = computed(() => {
    const s = samples.value
    if (time.value == null || !s?.length) return null
    let low = 0
    let high = s.length - 1
    while (low < high) {
      const middle = Math.ceil((low + high) / 2)
      if (s[middle].time <= time.value) low = middle
      else high = middle - 1
    }
    return low
  })

  function seek(next: number) {
    const clamped = Math.max(start.value, Math.min(end.value, next))
    timeRef = clamped
    time.value = clamped
  }

  return {
    available, playing, speed, start, end, index,
    time: computed(() => time.value ?? start.value),
    setSpeed: (v: number) => { speed.value = v },
    seek,
    pause: () => { playing.value = false },
    toggle: () => {
      if (!playing.value && (timeRef == null || timeRef >= end.value)) seek(start.value)
      playing.value = !playing.value
    },
    restart: () => { playing.value = false; seek(start.value) },
  }
}
