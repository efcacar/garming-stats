import { dateTag } from '../i18n'
import { differenceInCalendarDays } from 'date-fns'

export function startOfWeek(offsetWeeks = 0): Date {
  const d = new Date()
  const day = d.getDay()
  const diff = day === 0 ? -6 : 1 - day
  d.setDate(d.getDate() + diff - offsetWeeks * 7)
  d.setHours(0, 0, 0, 0)
  return d
}

export function endOfWeek(offsetWeeks = 0): Date {
  const monday = startOfWeek(offsetWeeks)
  const sunday = new Date(monday)
  sunday.setDate(monday.getDate() + 6)
  sunday.setHours(23, 59, 59, 999)
  return sunday
}

export function monthKey(isoDate: string): string {
  return isoDate.slice(0, 7)
}

export function daysAgo(isoDate: string): number {
  return differenceInCalendarDays(new Date(), new Date(isoDate))
}

export function isoToday(): string {
  return new Date().toISOString().slice(0, 10)
}

export function isoDateOffset(days: number): string {
  const d = new Date()
  d.setDate(d.getDate() - days)
  return d.toISOString().slice(0, 10)
}

const cap = (s: string) => s.charAt(0).toUpperCase() + s.slice(1)

/** Short month names (Jan…Dec) in the current language. */
export function monthNames(): string[] {
  const f = new Intl.DateTimeFormat(dateTag(), { month: 'short' })
  return Array.from({ length: 12 }, (_, i) => cap(f.format(new Date(2021, i, 15)).replace('.', '')))
}

/** Short weekday names starting on Monday, in the current language. */
export function dayNames(): string[] {
  const f = new Intl.DateTimeFormat(dateTag(), { weekday: 'short' })
  return Array.from({ length: 7 }, (_, i) => cap(f.format(new Date(2021, 0, 4 + i)).replace('.', '')))
}
