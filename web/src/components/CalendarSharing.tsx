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
        {open ? 'Ocultar partilha' : 'Gerir partilha'}
      </button>
      {open && (
        <div className="form-stack">
          <p className="field-hint">Partilhe com uma conta ativa existente. Os editores podem alterar eventos e tarefas, mas apenas o proprietário pode gerir convites ou mover eventos entre calendários.</p>
          <form className="form-stack" onSubmit={(e) => {
            e.preventDefault()
            if (email.trim()) grant.mutate({ email: email.trim(), canEdit })
          }}>
            <input className="form-bare-input" type="email" required maxLength={320} aria-label="Email da conta" placeholder="Endereço de email" value={email} onChange={(e) => setEmail(e.target.value)} />
            <select className="form-select" aria-label="Permissão de partilha" value={canEdit ? 'editor' : 'reader'} onChange={(e) => setCanEdit(e.target.value === 'editor')}>
              <option value="reader">Pode consultar</option>
              <option value="editor">Pode editar</option>
            </select>
            <button type="submit" className="btn-primary" disabled={busy || !email.trim()}>Partilhar calendário</button>
          </form>
          {shares.isLoading && <p className="field-hint">A carregar…</p>}
          {shares.error && <p className="error">{shares.error.message}</p>}
          {shares.data?.length === 0 && <p className="field-hint">Este calendário é privado.</p>}
          {shares.data?.map((share) => (
            <div className="cal-sub-actions" key={share.userId}>
              <span>{share.email}{!share.active ? ' (inativo)' : ''}</span>
              <select className="form-select" aria-label={'Permissão de ' + share.email} disabled={busy || !share.active} value={share.canEdit ? 'editor' : 'reader'}
                onChange={(e) => grant.mutate({ email: share.email, canEdit: e.target.value === 'editor' })}>
                <option value="reader">Pode consultar</option><option value="editor">Pode editar</option>
              </select>
              <button type="button" className="btn-ghost" disabled={busy} onClick={() => revoke.mutate(share.userId)}>Remover acesso</button>
            </div>
          ))}
          {error && <p className="error" role="alert">{error}</p>}
        </div>
      )}
    </div>
  )
}
