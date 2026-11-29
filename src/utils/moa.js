/*
 * MOA (Memorandum of Agreement) expiry helpers.
 *
 * The API works out each school's state (`moaState`) and days left
 * (`moaDaysRemaining`) in Services/MoaExpiration.cs, which also holds the
 * "Expiring Soon" window (ExpiringSoonDays). The web app only reads them.
 */

export const MOA_ACTIVE = 'Active'
export const MOA_EXPIRING_SOON = 'Expiring Soon'
export const MOA_EXPIRED = 'Expired'

const BADGE_CLASS = {
  [MOA_ACTIVE]: 'badge-success',
  [MOA_EXPIRING_SOON]: 'badge-warning',
  [MOA_EXPIRED]: 'badge-danger'
}

/** Badge class for a school's MOA state ("badge-secondary" when there is no expiry date). */
export function moaBadgeClass(state) {
  return BADGE_CLASS[state] || 'badge-secondary'
}

/** "Jan 5, 2027" from an ISO date such as "2027-01-05T00:00:00". */
export function formatMoaDate(value) {
  const date = value ? new Date(String(value).slice(0, 10) + 'T00:00:00') : null
  return date && !Number.isNaN(date.getTime())
    ? date.toLocaleDateString('en-US', { month: 'long', day: 'numeric', year: 'numeric' })
    : '-'
}

/** "Expires today", "1 day left", "12 days left". */
export function daysLeftLabel(days) {
  if (days == null) return ''
  if (days <= 0) return 'Expires today'
  return days === 1 ? '1 day left' : `${days} days left`
}

/** The school with this name (case and outer spaces ignored), or undefined. */
export function findSchool(schools, name) {
  const key = (name || '').trim().toLowerCase()
  return (schools || []).find((s) => (s.name || '').trim().toLowerCase() === key)
}

export function isMoaExpired(school) {
  return school?.moaState === MOA_EXPIRED
}

/** Shown when HR tries to accept or hire an intern from a school with an expired MOA. */
export function moaBlockedMessage(school) {
  return `The MOA for ${school.name} expired on ${formatMoaDate(school.moaExpiry)}. ` +
    'Please renew the MOA before accepting interns from this institution.'
}

export const MOA_BLOCKED_TITLE = 'Cannot Accept Intern'
