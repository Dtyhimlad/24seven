// What the quick create form and the full editor share: the repeat presets (named after the
// event's own start), reminder wording, and the reminders a new event starts with.

import { weekdayLabel, weekdayOf } from './rrule'

export type ReminderValue = { minutesBefore: number; channel: string }

/** Repeat presets as written to the API. The full editor recognizes these rules as presets. */
export const REPEAT_RULES = {
  none: '',
  daily: 'FREQ=DAILY',
  weekdays: 'FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR',
  weekly: 'FREQ=WEEKLY',
  monthly: 'FREQ=MONTHLY',
  yearly: 'FREQ=YEARLY',
} as const

export type RepeatPreset = keyof typeof REPEAT_RULES

/** The presets with labels that name the start's own day ("Weekly on Wednesday"). */
export function repeatPresets(start: Date): { preset: RepeatPreset; rule: string; label: string }[] {
  const weekday = weekdayLabel(weekdayOf(start), 'long')
  const dayOfMonth = start.getDate()
  const yearly = start.toLocaleDateString('pt-PT', { day: 'numeric', month: 'long' })
  return [
    { preset: 'none', rule: REPEAT_RULES.none, label: 'Não se repete' },
    { preset: 'daily', rule: REPEAT_RULES.daily, label: 'Todos os dias' },
    { preset: 'weekdays', rule: REPEAT_RULES.weekdays, label: 'Dias úteis (segunda a sexta)' },
    { preset: 'weekly', rule: REPEAT_RULES.weekly, label: `Semanalmente: ${weekday}` },
    { preset: 'monthly', rule: REPEAT_RULES.monthly, label: `Mensalmente no dia ${dayOfMonth}` },
    { preset: 'yearly', rule: REPEAT_RULES.yearly, label: `Anualmente em ${yearly}` },
  ]
}

export const REMINDER_OFFSETS: { label: string; short: string; value: number }[] = [
  { label: 'No início do evento', short: 'No início', value: 0 },
  { label: '5 minutos antes', short: '5 min antes', value: 5 },
  { label: '10 minutos antes', short: '10 min antes', value: 10 },
  { label: '15 minutos antes', short: '15 min antes', value: 15 },
  { label: '30 minutos antes', short: '30 min antes', value: 30 },
  { label: '1 hora antes', short: '1 hora antes', value: 60 },
  { label: '2 horas antes', short: '2 horas antes', value: 120 },
  { label: '1 dia antes', short: '1 dia antes', value: 1440 },
  { label: '1 semana antes', short: '1 semana antes', value: 10080 },
]

export const channelLabel = (channel: string) => (channel === 'WebPush' ? 'Notificação' : 'Email')

/** "15 min antes · Notification" — or a plain minute count for an offset no preset names. */
export function describeReminder(r: ReminderValue): string {
  const preset = REMINDER_OFFSETS.find((o) => o.value === r.minutesBefore)
  return `${preset?.short ?? `${r.minutesBefore} min antes`} · ${channelLabel(r.channel)}`
}

/** The reminders a new event in `calendar` starts with: the calendar's defaults for a timed
 *  event, none for an all-day one (a minutes-before-midnight reminder isn't what anyone means). */
export function defaultRemindersFor(
  calendar: { defaultReminders?: { minutesBefore: number | string; channel: string }[] | null } | undefined,
  allDay: boolean,
): ReminderValue[] {
  if (allDay || !calendar?.defaultReminders) return []
  return calendar.defaultReminders.map((r) => ({ minutesBefore: Number(r.minutesBefore), channel: r.channel }))
}

export const sameReminders = (a: ReminderValue[], b: ReminderValue[]) =>
  a.length === b.length && a.every((r, i) => r.minutesBefore === b[i].minutesBefore && r.channel === b[i].channel)
