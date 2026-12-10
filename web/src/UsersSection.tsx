import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  activateUser, createResetLink, deleteUser, listUsers, setUserAdmin, setUserDisabled, type UserAccount,
} from './api/admin'
import ConfirmDialog from './components/ConfirmDialog'
import { formatRelative } from './lib/dates'

type Filter = 'all' | 'waiting' | 'disabled'

/** What a confirmation dialog is about to do. */
type Pending = { title: string; message: string; label: string; run: () => Promise<void> }

/**
 * The admin's user page: every account on the server, with what can be done to it. The admin's own
 * row offers nothing that would lock them out (the server refuses it too).
 */
export default function UsersSection() {
  const queryClient = useQueryClient()
  const { data: users = [], isLoading, error: loadError } = useQuery({ queryKey: ['admin-users'], queryFn: listUsers })
  const [filter, setFilter] = useState<Filter>('all') // waiting accounts are listed first anyway
  const [confirm, setConfirm] = useState<Pending | null>(null)
  const [resetLink, setResetLink] = useState<{ email: string; link: string } | null>(null)
  const [copied, setCopied] = useState(false)

  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ['admin-users'] })
    void queryClient.invalidateQueries({ queryKey: ['profile'] }) // the badge's count of waiting accounts
  }
  const action = useMutation({ mutationFn: (run: () => Promise<void>) => run(), onSuccess: refresh })
  const reset = useMutation({
    mutationFn: (u: UserAccount) => createResetLink(u.id).then((link) => ({ email: u.email, link })),
    onSuccess: (r) => {
      setCopied(false)
      setResetLink(r)
    },
  })

  const waiting = users.filter((u) => !u.active).length
  const disabled = users.filter((u) => u.disabled).length
  const shown = users.filter((u) => (filter === 'waiting' ? !u.active : filter === 'disabled' ? u.disabled : true))
  const busy = action.isPending || reset.isPending
  const error = action.error ?? reset.error ?? loadError

  return (
    <div className="settings-card">
      <h2>Utilizadores</h2>
      <p className="settings-sub">
        Contas deste servidor. Os novos registos aguardam ativação. Uma conta desativada perde acesso em todos os dispositivos, mas mantém os seus dados.
      </p>

      <div className="segmented users-filter" role="tablist">
        {(
          [
            ['all', `Todos (${users.length})`],
            ['waiting', `Por ativar (${waiting})`],
            ['disabled', `Desativados (${disabled})`],
          ] as const
        ).map(([key, label]) => (
          <button
            key={key}
            type="button"
            role="tab"
            aria-selected={filter === key}
            className={filter === key ? 'active' : ''}
            onClick={() => setFilter(key)}
          >
            {label}
          </button>
        ))}
      </div>

      {!isLoading && shown.length === 0 && (
        <p className="field-hint">{filter === 'waiting' ? 'Não há contas por ativar.' : filter === 'disabled' ? 'Não há contas desativadas.' : 'Não há contas.'}</p>
      )}

      <ul className="users-list">
        {shown.map((u) => (
          <li key={u.id} className="users-row">
            <div className="users-main">
              <span className="users-email">{u.email}</span>
              <span className="users-badges">
                {u.isYou && <span className="users-badge">A sua conta</span>}
                {u.isAdmin && <span className="users-badge users-badge-admin">Administrador</span>}
                {!u.active && <span className="users-badge users-badge-waiting">Por ativar</span>}
                {u.disabled && <span className="users-badge users-badge-disabled">Desativada</span>}
              </span>
              <span className="field-hint">
                {u.createdAt ? `Registo: ${new Date(u.createdAt).toLocaleDateString('pt-PT')}` : 'Registo anterior à recolha desta informação'}
                {' · '}
                {u.lastActiveAt ? `ativo ${formatRelative(new Date(u.lastActiveAt))}` : 'ainda sem atividade'}
              </span>
            </div>
            <div className="users-actions">
              {!u.active && (
                <button type="button" className="btn-primary" disabled={busy} onClick={() => action.mutate(() => activateUser(u.id))}>
                  Ativar
                </button>
              )}
              {u.active && (
                <button type="button" className="btn-ghost" disabled={busy} onClick={() => reset.mutate(u)}>
                  Ligação de recuperação
                </button>
              )}
              {!u.isYou && u.active && !u.disabled && (
                <button
                  type="button"
                  className="btn-ghost"
                  disabled={busy}
                  onClick={() =>
                    u.isAdmin
                      ? setConfirm({
                          title: 'Remover permissões de administrador',
                          message: `${u.email} deixará de poder gerir contas.`,
                          label: 'Remover administrador',
                          run: () => setUserAdmin(u.id, false),
                        })
                      : setConfirm({
                          title: 'Tornar administrador',
                          message: `${u.email} poderá ativar, desativar e eliminar contas, incluindo a sua.`,
                          label: 'Tornar administrador',
                          run: () => setUserAdmin(u.id, true),
                        })
                  }
                >
                  {u.isAdmin ? 'Remover administrador' : 'Tornar administrador'}
                </button>
              )}
              {!u.isYou && u.active && (
                <button
                  type="button"
                  className="btn-ghost"
                  disabled={busy}
                  onClick={() =>
                    u.disabled
                      ? action.mutate(() => setUserDisabled(u.id, false))
                      : setConfirm({
                          title: 'Desativar conta',
                          message: `${u.email} terminará sessão em todos os dispositivos e não poderá entrar até ser reativado. Nenhum dado será eliminado.`,
                          label: 'Desativar',
                          run: () => setUserDisabled(u.id, true),
                        })
                  }
                >
                  {u.disabled ? 'Ativar' : 'Desativar'}
                </button>
              )}
              {!u.isYou && (
                <button
                  type="button"
                  className="btn-ghost users-delete"
                  disabled={busy}
                  onClick={() =>
                    setConfirm({
                      title: 'Eliminar conta',
                      message: u.active
                        ? `Eliminar ${u.email} e todos os seus calendários, eventos, tarefas e definições? Esta ação é irreversível.`
                        : `Remover o registo ${u.email}? Nunca foi ativado.`,
                      label: u.active ? 'Eliminar conta' : 'Remover',
                      run: () => deleteUser(u.id),
                    })
                  }
                >
                  {u.active ? 'Eliminar' : 'Remover'}
                </button>
              )}
            </div>
          </li>
        ))}
      </ul>

      {resetLink && (
        <div className="users-reset">
          <p className="field-hint">
            Ligação de recuperação para <b>{resetLink.email}</b>. É válida uma única vez durante duas horas. Partilhe-a em privado, pois quem a abrir pode definir a palavra-passe.
          </p>
          <div className="users-reset-row">
            <input readOnly value={resetLink.link} onFocus={(e) => e.currentTarget.select()} aria-label="Ligação de recuperação" />
            <button
              type="button"
              className="btn-ghost"
              onClick={() => {
                void navigator.clipboard?.writeText(resetLink.link).then(() => setCopied(true))
              }}
            >
              {copied ? 'Copiado' : 'Copiar'}
            </button>
            <button type="button" className="btn-ghost" onClick={() => setResetLink(null)}>
              Fechar
            </button>
          </div>
        </div>
      )}

      {error && <p className="error">{(error as Error).message}</p>}

      {confirm && (
        <ConfirmDialog
          title={confirm.title}
          message={confirm.message}
          confirmLabel={confirm.label}
          onClose={() => setConfirm(null)}
          onConfirm={() => {
            const run = confirm.run
            setConfirm(null)
            action.mutate(run)
          }}
        />
      )}
    </div>
  )
}
