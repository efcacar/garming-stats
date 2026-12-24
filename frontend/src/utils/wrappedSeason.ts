/** The yearly "Wrapped" is available from 15 to 31 December (local time). */
export function isWrappedSeason(now = new Date()): boolean {
  return now.getMonth() === 11 && now.getDate() >= 15
}

export const wrappedYear = (now = new Date()) => now.getFullYear()
