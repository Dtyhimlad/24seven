import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { grantCalendarShare, listCalendarShares, revokeCalendarShare } from '../api/calendars'

export default function CalendarSharing({ calendarId }: { calendarId: string }) {
  const queryClient = useQueryClient()
  const key = ['calendar-shares', calendarId]
  const [open, setOpen] = useState(false)
  const [email, setEmail] = useState('')
  const [canEdit, setCanEdit] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const shares = useQuery({ queryKey: key, queryFn: () => listCalendarShares(calendarId), enabled: open })
  const grant = useMutation({
    mutationFn: (v: { email: string; canEdit: boolean }) => grantCalendarShare(calendarId, v.email, v.canEdit),
    onSuccess: () => { setEmail(''); setError(null); void queryClient.invalidateQueries({ queryKey: key }) },
    onError: (e: Error) => setError(e.message),
  })
  const revoke = useMutation({
    mutationFn: (id: string) => revokeCalendarShare(calendarId, id),
    onSuccess: () => { setError(null); void queryClient.invalidateQueries({ queryKey: key }) },
    onError: (e: Error) => setError(e.message),
  })
  const busy = grant.isPending || revoke.isPending
  return (
    <div className="cal-sub">
      <button type="button" className="btn-ghost" aria-expanded={open} onClick={() => setOpen(!open)}>
        {open ? 'Hide sharing' : 'Manage sharing'}
      </button>
      {open && (
        <div className="form-stack">
          <p className="field-hint">Share with an existing active account. Editors can change appointments and tasks, but only you can manage invitations or move events between calendars.</p>
          <form className="form-stack" onSubmit={(e) => {
            e.preventDefault()
            if (email.trim()) grant.mutate({ email: email.trim(), canEdit })
          }}>
            <input className="form-bare-input" type="email" required maxLength={320} aria-label="Account email" placeholder="Email address" value={email} onChange={(e) => setEmail(e.target.value)} />
            <select className="form-select" aria-label="Sharing permission" value={canEdit ? 'editor' : 'reader'} onChange={(e) => setCanEdit(e.target.value === 'editor')}>
              <option value="reader">Can view</option>
              <option value="editor">Can edit</option>
            </select>
            <button type="submit" className="btn-primary" disabled={busy || !email.trim()}>Share calendar</button>
          </form>
          {shares.isLoading && <p className="field-hint">Loading…</p>}
          {shares.error && <p className="error">{shares.error.message}</p>}
          {shares.data?.length === 0 && <p className="field-hint">This calendar is private.</p>}
          {shares.data?.map((share) => (
            <div className="cal-sub-actions" key={share.userId}>
              <span>{share.email}{!share.active ? ' (inactive)' : ''}</span>
              <select className="form-select" aria-label={'Permission for ' + share.email} disabled={busy || !share.active} value={share.canEdit ? 'editor' : 'reader'}
                onChange={(e) => grant.mutate({ email: share.email, canEdit: e.target.value === 'editor' })}>
                <option value="reader">Can view</option><option value="editor">Can edit</option>
              </select>
              <button type="button" className="btn-ghost" disabled={busy} onClick={() => revoke.mutate(share.userId)}>Remove access</button>
            </div>
          ))}
          {error && <p className="error" role="alert">{error}</p>}
        </div>
      )}
    </div>
  )
}
