import type { Sport } from '../types/garmin'
import { daysAgo } from './date'

export function gearTypeLabel(type: string): string {
  const labels: Record<string, string> = {
    Shoes: 'Zapatillas',
    Bike: 'Bicicleta',
    Wetsuit: 'Traje de neopreno',
    Watch: 'Reloj',
  }
  return labels[type] ?? type
}

export function fmtNum(n: number): string {
  return Math.round(n).toString().replace(/\B(?=(\d{3})+(?!\d))/g, '.')
}

export function formatPace(secPerKm: number | null): string {
  if (!secPerKm) return '–'
  const m = Math.floor(secPerKm / 60)
  const s = Math.round(secPerKm % 60)
  return `${m}:${String(s).padStart(2, '0')} /km`
}

export function formatDuration(seconds: number): string {
  const h = Math.floor(seconds / 3600)
  const m = Math.floor((seconds % 3600) / 60)
  const s = Math.round(seconds % 60)
  if (h > 0) return `${h}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
  return `${m}:${String(s).padStart(2, '0')}`
}

export function formatDistance(km: number, sport: Sport): string {
  if (sport === 'swimming') {
    const m = Math.round(km * 1000)
    return m >= 1000 ? `${(m / 1000).toFixed(2)} km` : `${m} m`
  }
  return `${km.toFixed(2)} km`
}

export function formatElevation(m: number): string {
  return `${Math.round(m)} m`
}

export function formatDate(isoString: string): string {
  const d = new Date(isoString)
  return d.toLocaleDateString('es-ES', { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' })
}

export function formatShortDate(isoString: string, includeYear = false): string {
  const d = new Date(isoString.slice(0, 10) + 'T00:00:00')
  return d.toLocaleDateString('es-ES', {
    day: 'numeric',
    month: 'short',
    ...(includeYear ? { year: 'numeric' } : {}),
  })
}

export function formatRelativeTime(isoString: string): string {
  const days = daysAgo(isoString)
  if (days === 0) return 'Hoy'
  if (days === 1) return 'Ayer'
  if (days < 7) return `Hace ${days} días`
  if (days < 30) return `Hace ${Math.floor(days / 7)} sem.`
  if (days < 365) return `Hace ${Math.floor(days / 30)} meses`
  return `Hace ${Math.floor(days / 365)} años`
}

export function sportLabel(sport: Sport): string {
  const labels: Record<Sport, string> = {
    running: 'Running',
    cycling: 'Ciclismo',
    swimming: 'Natación',
    walking: 'Caminar',
    strength: 'Fuerza',
    padel: 'Pádel',
    other: 'Otro',
  }
  return labels[sport] ?? sport
}

export function sportIcon(sport: Sport): string {
  const icons: Record<Sport, string> = {
    running: '🏃',
    cycling: '🚴',
    swimming: '🏊',    walking: '🚶',
    strength: '💪',
    padel: '🎾',    other: '⚡',
  }
  return icons[sport] ?? '⚡'
}

export function sportColor(sport: Sport): string {
  const colors: Record<Sport, string> = {
    running: '#ef4444',
    cycling: '#f97316',
    swimming: '#3b82f6',
    walking: '#22c55e',
    strength: '#a855f7',
    padel: '#06b6d4',
    other: '#8b5cf6',
  }
  return colors[sport] ?? '#6b7280'
}
