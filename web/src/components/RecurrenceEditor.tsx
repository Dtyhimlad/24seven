import { useState } from 'react'
import DateTimeField from './DateTimeField'
import { addDays, dayKey } from '../lib/dates'
import {
  describeSpec, MAX_COUNT, MAX_INTERVAL, nthWeekdayOf, weekdayLabel, WEEKDAYS,
  type Freq, type RuleSpec, type Weekday,
} from '../lib/rrule'

const UNITS: { freq: Freq; one: string; many: string }[] = [
  { freq: 'DAILY', one: 'dia', many: 'dias' },
  { freq: 'WEEKLY', one: 'semana', many: 'semanas' },
  { freq: 'MONTHLY', one: 'mês', many: 'meses' },
  { freq: 'YEARLY', one: 'ano', many: 'anos' },
]

const ORDINAL: Record<number, string> = { 1: '1.º', 2: '2.º', 3: '3.º', 4: '4.º', [-1]: 'último' }

/**
 * A whole-number input that lets the field be cleared while typing, and only reports values in
 * 1…max. Leaving it empty (or out of range) snaps back to the last good value.
 */
function CountInput({
  value, max, onChange, id, ariaLabel,
}: { value: number; max: number; onChange: (n: number) => void; id?: string; ariaLabel: string }) {
  const [text, setText] = useState(String(value))
  const [shown, setShown] = useState(value)
  if (shown !== value) {
    // The value changed from outside (another control): follow it.
    setShown(value)
    setText(String(value))
  }
  return (
    <input
      id={id}
      className="repeat-num"
      type="number"
      inputMode="numeric"
      min={1}
      max={max}
      value={text}
      aria-label={ariaLabel}
      onChange={(e) => {
        setText(e.target.value)
        const n = Number(e.target.value)
        if (Number.isInteger(n) && n >= 1 && n <= max) {
          setShown(n)
          onChange(n)
        }
      }}
      onBlur={() => setText(String(value))}
    />
  )
}

/**
 * The custom-repeat panel: every N days/weeks/months/years, on which weekdays, monthly by day or
 * by weekday-of-the-month, and when it ends. Controlled — the event editor owns the spec and turns
 * it into the RRULE, so a rule is only rewritten when something here actually changes.
 */
export default function RecurrenceEditor({
  spec,
  start,
  firstDay,
  onChange,
}: {
  spec: RuleSpec
  /** The series' first occurrence (local) — anchors "day 13" and "the second Tuesday". */
  start: Date
  /** 0 = Sunday, 1 = Monday: the order the weekday toggles are shown in. */
  firstDay: 0 | 1
  onChange: (spec: RuleSpec) => void
}) {
  const set = (patch: Partial<RuleSpec>) => onChange({ ...spec, ...patch })
  const days: Weekday[] = firstDay === 1 ? [...WEEKDAYS] : ['SU', ...WEEKDAYS.slice(0, 6)]
  const nth = nthWeekdayOf(start)
  const startDay = dayKey(start)

  const toggleDay = (d: Weekday) => {
    const next = spec.byDay.includes(d) ? spec.byDay.filter((x) => x !== d) : [...spec.byDay, d]
    if (next.length > 0) set({ byDay: next }) // a weekly rule needs at least one day
  }

  return (
    <div className="repeat-editor">
      <div className="repeat-row">
        <label htmlFor="repeat-interval">A cada</label>
        <CountInput
          id="repeat-interval"
          value={spec.interval}
          max={MAX_INTERVAL}
          ariaLabel="Intervalo de repetição"
          onChange={(interval) => set({ interval })}
        />
        <select aria-label="Unidade de repetição" value={spec.freq} onChange={(e) => set({ freq: e.target.value as Freq })}>
          {UNITS.map((u) => (
            <option key={u.freq} value={u.freq}>
              {spec.interval === 1 ? u.one : u.many}
            </option>
          ))}
        </select>
      </div>

      {spec.freq === 'WEEKLY' && (
        <div className="repeat-days" role="group" aria-label="Nestes dias">
          {days.map((d) => (
            <button
              key={d}
              type="button"
              className={'repeat-day' + (spec.byDay.includes(d) ? ' active' : '')}
              aria-pressed={spec.byDay.includes(d)}
              title={weekdayLabel(d, 'long')}
              onClick={() => toggleDay(d)}
            >
              {weekdayLabel(d)}
            </button>
          ))}
        </div>
      )}

      {(spec.freq === 'MONTHLY' || spec.freq === 'YEARLY') && (
        <div className="repeat-choices" role="radiogroup" aria-label={spec.freq === 'MONTHLY' ? 'Dia do mês' : 'Dia do ano'}>
          <label className="repeat-choice">
            <input type="radio" checked={spec.monthly === 'day'} onChange={() => set({ monthly: 'day' })} />
            {spec.freq === 'MONTHLY'
              ? `No dia ${start.getDate()}`
              : `Em ${start.toLocaleDateString('pt-PT', { month: 'long', day: 'numeric' })}`}
          </label>
          <label className="repeat-choice">
            <input type="radio" checked={spec.monthly === 'weekday'} onChange={() => set({ monthly: 'weekday' })} />
            {ORDINAL[nth.n]} ({weekdayLabel(nth.day, 'long')})
            {spec.freq === 'YEARLY' && ` de ${start.toLocaleDateString('pt-PT', { month: 'long' })}`}
          </label>
        </div>
      )}

      <div className="repeat-choices" role="radiogroup" aria-label="Termina">
        <span className="repeat-label">Termina</span>
        <label className="repeat-choice">
          <input type="radio" checked={spec.end.kind === 'never'} onChange={() => set({ end: { kind: 'never' } })} />
          Nunca
        </label>
        <div className="repeat-choice">
          <input
            type="radio"
            aria-label="Termina numa data"
            checked={spec.end.kind === 'until'}
            onChange={() => set({ end: { kind: 'until', date: addDays(startDay, 90) } })}
          />
          <span>Em</span>
          {spec.end.kind === 'until' && (
            <DateTimeField
              ariaLabel="Última data"
              allDay
              value={spec.end.date}
              // A series that ends before it starts is just its first occurrence; don't allow it.
              onChange={(date) => set({ end: { kind: 'until', date: date < startDay ? startDay : date } })}
            />
          )}
        </div>
        <div className="repeat-choice">
          <input
            type="radio"
            aria-label="Termina após um número de ocorrências"
            checked={spec.end.kind === 'count'}
            onChange={() => set({ end: { kind: 'count', count: 10 } })}
          />
          <span>Após</span>
          {spec.end.kind === 'count' && (
            <>
              <CountInput
                value={spec.end.count}
                max={MAX_COUNT}
                ariaLabel="Número de ocorrências"
                onChange={(count) => set({ end: { kind: 'count', count } })}
              />
              <span>vezes</span>
            </>
          )}
        </div>
      </div>

      <p className="field-hint repeat-summary">{describeSpec(spec, start)}</p>
    </div>
  )
}
