import { useEffect, useMemo, useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { deleteAvatar, getProfile, uploadAvatar } from './api/profile'
import { exportIcs, importIcs } from './api/events'
import {
  REFRESH_CHOICES,
  createCalendar,
  deleteCalendar,
  listCalendars,
  refreshCalendar,
  renameCalendar,
  setCalendarCategory,
  setCalendarReminders,
  setRefreshInterval,
  subscribeCalendar,
  type CalendarDto,
  type ReminderDefault,
} from './api/calendars'
import { REMINDER_OFFSETS } from './lib/eventForm'
import { createCategory, deleteCategory, listCategories, updateCategory, type CategoryDto } from './api/categories'
import { deleteMailAccount, getMailAccount, saveMailAccount, testMailAccount } from './api/mailAccount'
import { changePassword } from './api/password'
import UsersSection from './UsersSection'
import { useClock } from './clock'
import { useWeekStart, type WeekStartPref } from './weekStart'
import { COLOR_PRESETS, THEMES, useAppearance, type ThemeId } from './lib/appearance'
import {
  disableNotifications, enableNotifications, getNotifyMode, isLocalNotifySupported,
  pushPermission, type NotifyMode,
} from './push/webPush'
import { startLocalReminderPoller, stopLocalReminderPoller } from './push/localReminders'
import Logo from './Logo'
import ConfirmDialog from './components/ConfirmDialog'
import CategoryPicker from './components/CategoryPicker'
import { downloadIcs } from './lib/download'
import { formatRelative } from './lib/dates'
import { markBackedUp } from './lib/backupReminder'
import { nextCategoryColor } from './lib/categoryColors'
import SessionsCard from './SessionsCard'
import OutboxCard from './OutboxCard'
import CalendarSharing from './components/CalendarSharing'
import AppDownloads from './components/AppDownloads'

export type Section = 'general' | 'calendars' | 'categories' | 'sync' | 'security' | 'email' | 'users' | 'about' | 'downloads'

/** Dedicated, full-page settings screen: sidebar nav + a content card per section. */
export default function SettingsPage({
  onBack,
  onLogout,
  initialSection,
}: {
  onBack: () => void
  onLogout: () => void
  initialSection?: Section
}) {
  const [section, setSection] = useState<Section>(initialSection ?? 'general')
  // For the admin-only Users section (cached: the app has the profile already).
  const { data: profile } = useQuery({ queryKey: ['profile'], queryFn: getProfile })

  return (
    <div className="settings">
      <header className="settings-header">
        <button className="settings-back" onClick={onBack} aria-label="Voltar ao calendário">
          <ChevronLeft />
        </button>
        <Logo />
        <h1>Definições</h1>
      </header>

      <div className="settings-body">
        <nav className="settings-nav">
          <button className={navClass(section === 'general')} onClick={() => setSection('general')}>
            <UserIcon /> Geral
          </button>
          <button className={navClass(section === 'calendars')} onClick={() => setSection('calendars')}>
            <CalendarIcon /> Calendários
          </button>
          <button className={navClass(section === 'categories')} onClick={() => setSection('categories')}>
            <TagIcon /> Categorias
          </button>
          <button className={navClass(section === 'sync')} onClick={() => setSection('sync')}>
            <PhoneIcon /> Sincronização
          </button>
          <button className={navClass(section === 'downloads')} onClick={() => setSection('downloads')}>
            <PhoneIcon /> Descarregar aplicações
          </button>
          <button className={navClass(section === 'security')} onClick={() => setSection('security')}>
            <ShieldIcon /> Segurança
          </button>
          <button className={navClass(section === 'email')} onClick={() => setSection('email')}>
            <MailIcon /> Email
          </button>
          {profile?.isAdmin && (
            <button className={navClass(section === 'users')} onClick={() => setSection('users')}>
              <UsersIcon /> Utilizadores
              {Number(profile.pendingAccounts) > 0 && <span className="settings-nav-count">{profile.pendingAccounts}</span>}
            </button>
          )}
          <button className={navClass(section === 'about')} onClick={() => setSection('about')}>
            <InfoIcon /> Sobre
          </button>
          <div className="settings-nav-divider" />
          <button className="settings-nav-item settings-signout" onClick={onLogout}>
            <SignOutIcon /> Terminar sessão
          </button>
        </nav>

        <div className="settings-content">
          {section === 'general' ? (
            <GeneralSection />
          ) : section === 'calendars' ? (
            <CalendarsSection />
          ) : section === 'categories' ? (
            <CategoriesSection />
          ) : section === 'sync' ? (
            <SyncSection />
          ) : section === 'downloads' ? (
            <AppDownloads />
          ) : section === 'email' ? (
            <EmailSection />
          ) : section === 'users' && profile?.isAdmin ? (
            <UsersSection />
          ) : section === 'about' ? (
            <AboutSection />
          ) : (
            <>
              <SecuritySection onLogout={onLogout} />
              <SessionsCard onSignedOutEverywhere={onLogout} />
            </>
          )}
        </div>
      </div>

      <footer className="settings-foot">24seven · alojamento próprio</footer>
    </div>
  )
}

/**
 * Password change. Succeeding here signs every session out — including this one — so the form
 * hands straight over to the login screen rather than leaving the app in a state where the next
 * request will 401.
 */
function SecuritySection({ onLogout }: { onLogout: () => void }) {
  const [current, setCurrent] = useState('')
  const [next, setNext] = useState('')
  const [confirm, setConfirm] = useState('')
  const [confirmBlurred, setConfirmBlurred] = useState(false)

  const mismatch = confirm.length > 0 && confirm !== next
  const showMismatch = mismatch && confirmBlurred

  const mutation = useMutation({ mutationFn: () => changePassword(current, next) })

  return (
    <form
      className="settings-card"
      onSubmit={(e) => {
        e.preventDefault()
        if (mismatch) {
          setConfirmBlurred(true)
          return
        }
        mutation.mutate()
      }}
    >
      <h2>Palavra-passe</h2>
      <p className="settings-sub">
        Alterar a palavra-passe termina a sessão em todos os dispositivos, incluindo este. As aplicações ligadas por CalDAV também precisarão da nova palavra-passe.
      </p>

      {mutation.isSuccess ? (
        <div className="field-stack">
          <p className="settings-note">Palavra-passe alterada. Inicie novamente sessão para continuar.</p>
          <button type="button" className="btn-primary" onClick={onLogout}>
            Iniciar sessão
          </button>
        </div>
      ) : (
        <div className="field-stack">
          <div className="field">
            <label htmlFor="current-password">Palavra-passe atual</label>
            <input
              id="current-password"
              type="password"
              autoComplete="current-password"
              value={current}
              required
              onChange={(e) => setCurrent(e.target.value)}
            />
          </div>
          <div className="field">
            <label htmlFor="new-password">Nova palavra-passe</label>
            <input
              id="new-password"
              type="password"
              autoComplete="new-password"
              placeholder="Pelo menos 8 caracteres"
              value={next}
              required
              minLength={8}
              onChange={(e) => setNext(e.target.value)}
            />
          </div>
          <div className="field">
            <label htmlFor="new-password-confirm">Confirmar nova palavra-passe</label>
            <input
              id="new-password-confirm"
              type="password"
              autoComplete="new-password"
              value={confirm}
              required
              aria-invalid={showMismatch}
              aria-describedby={showMismatch ? 'new-password-error' : undefined}
              onChange={(e) => setConfirm(e.target.value)}
              onBlur={() => setConfirmBlurred(true)}
            />
            {showMismatch && (
              <p id="new-password-error" className="field-error" role="alert">
                As palavras-passe não coincidem.
              </p>
            )}
          </div>

          {mutation.isError && <p className="error">{(mutation.error as Error).message}</p>}

          <button className="btn-primary" type="submit" disabled={mutation.isPending}>
            {mutation.isPending ? 'A alterar…' : 'Alterar palavra-passe'}
          </button>
        </div>
      )}
    </form>
  )
}

/** The three states of the week-start setting; null follows the browser locale. */
const WEEK_START_OPTIONS: readonly { label: string; value: WeekStartPref }[] = [
  { label: 'Automático', value: null },
  { label: 'Domingo', value: 'sunday' },
  { label: 'Segunda-feira', value: 'monday' },
]

/**
 * Device-level notification control. Enabling tries real Web Push (delivers when the app is
 * closed); on a browser that can't subscribe (e.g. Brave with Google services off) it falls back
 * to local notifications that fire while 24seven is open. Per-browser.
 */
function NotificationsCard() {
  const supported = isLocalNotifySupported()
  const [mode, setMode] = useState<NotifyMode | null>(null)
  const [busy, setBusy] = useState(false)
  const [notice, setNotice] = useState<string | null>(null)

  useEffect(() => {
    setMode(getNotifyMode())
  }, [])

  const enabled = mode !== null

  const toggle = async (on: boolean) => {
    setBusy(true)
    setNotice(null)
    try {
      if (on) {
        const result = await enableNotifications()
        if (result === 'denied') {
          setNotice('Blocked. Allow notifications for this site in your browser settings.')
          setMode(null)
        } else if (result === 'unsupported') {
          setNotice("Este navegador não consegue apresentar notificações.")
          setMode(null)
        } else {
          setMode(result)
          if (result === 'local') startLocalReminderPoller()
        }
      } else {
        await disableNotifications()
        stopLocalReminderPoller()
        setMode(null)
      }
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="settings-card">
      <h2>Notificações do navegador</h2>
      <p className="settings-sub">
        Receba lembretes como notificações neste navegador. Escolha «Notificação» nos lembretes de um evento. A aplicação móvel também apresenta estes lembretes.
      </p>
      {supported ? (
        <>
          <label className="toggle">
            <input type="checkbox" checked={enabled} disabled={busy} onChange={(e) => toggle(e.target.checked)} />
            <span>Ativar notificações neste dispositivo</span>
          </label>
          {enabled && mode === 'local' && (
            <p className="settings-hint">
              Este navegador não suporta notificações em segundo plano (ou estão desativadas). Os lembretes funcionam enquanto o 24seven estiver aberto ou instalado como aplicação.
            </p>
          )}
          {enabled && mode === 'push' && (
            <p className="settings-hint">As notificações funcionam mesmo quando o 24seven está fechado.</p>
          )}
          {notice && <p className="settings-hint">{notice}</p>}
          {pushPermission() === 'denied' && !notice && (
            <p className="settings-hint">As notificações deste site estão bloqueadas nas definições do navegador.</p>
          )}
        </>
      ) : (
        <p className="settings-hint">Este navegador não suporta notificações ou o site não utiliza uma ligação segura.</p>
      )}
    </div>
  )
}

function GeneralSection() {
  const queryClient = useQueryClient()
  const { hour12, setHour12 } = useClock()
  const { pref: weekStart, firstDay, setPref: setWeekStart } = useWeekStart()
  const { data: profile } = useQuery({ queryKey: ['profile'], queryFn: getProfile })
  const [file, setFile] = useState<File | null>(null)
  const [error, setError] = useState<string | null>(null)

  const localPreview = useMemo(() => (file ? URL.createObjectURL(file) : null), [file])
  const shownAvatar = localPreview ?? profile?.avatarDataUrl ?? null
  const initial = (profile?.email?.trim()?.[0] ?? '?').toUpperCase()

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['profile'] })
  const uploadMut = useMutation({
    mutationFn: uploadAvatar,
    onSuccess: () => { setFile(null); refresh() },
    onError: (e) => setError((e as Error).message),
  })
  const removeMut = useMutation({ mutationFn: deleteAvatar, onSuccess: () => { setFile(null); refresh() } })

  const [dataNotice, setDataNotice] = useState<string | null>(null)
  const { data: calendars = [] } = useQuery({ queryKey: ['calendars'], queryFn: listCalendars })
  const { data: categories = [] } = useQuery({ queryKey: ['categories'], queryFn: listCategories })

  // Export: with several calendars, pick which ones go into the file first.
  const [exportSel, setExportSel] = useState<string[] | null>(null) // null = picker closed
  // Import: the picked file waits here until a target calendar is chosen.
  const [pendingImport, setPendingImport] = useState<{ name: string; ics: string } | null>(null)
  const [importTarget, setImportTarget] = useState<string>('') // calendar id, or 'new'
  const [importNewName, setImportNewName] = useState('')
  // A new calendar's default category: every imported event without its own takes it (a holiday
  // file colors in one go).
  const [importCategoryId, setImportCategoryId] = useState<string | null>(null)

  const download = (blob: Blob) => {
    downloadIcs(blob)
    if (profile?.email) markBackedUp(profile.email)
  }

  const handleExport = async () => {
    setDataNotice(null)
    if (calendars.length > 1) {
      setPendingImport(null)
      setExportSel(calendars.filter((c) => !c.accessRole || c.accessRole === 'owner').map((c) => c.id)) // open the picker with everything ticked
      return
    }
    try {
      download(await exportIcs())
    } catch {
      setDataNotice('Falha na exportação.')
    }
  }

  const doExport = async () => {
    if (!exportSel?.length) return
    try {
      // Sending no filter when everything is selected keeps the URL clean.
      download(await exportIcs(exportSel.length === calendars.length ? undefined : exportSel))
      setExportSel(null)
    } catch {
      setDataNotice('Falha na exportação.')
    }
  }

  const handleImport = () => {
    setDataNotice(null)
    const input = document.createElement('input')
    input.type = 'file'
    input.accept = '.ics,text/calendar'
    input.onchange = async () => {
      const chosen = input.files?.[0]
      if (!chosen) return
      setExportSel(null)
      setPendingImport({ name: chosen.name, ics: await chosen.text() })
      setImportTarget(calendars[0]?.id ?? 'new')
      setImportNewName(chosen.name.replace(/\.ics$/i, ''))
      setImportCategoryId(null)
    }
    input.click()
  }

  const doImport = async () => {
    if (!pendingImport) return
    try {
      const target =
        importTarget === 'new'
          ? { newCalendarName: importNewName.trim() || 'Imported', newCalendarCategoryId: importCategoryId }
          : { calendarId: importTarget }
      const result = await importIcs(pendingImport.ics, target)
      await queryClient.invalidateQueries({ queryKey: ['events'] })
      await queryClient.invalidateQueries({ queryKey: ['calendars'] })
      await queryClient.invalidateQueries({ queryKey: ['categories'] })
      setPendingImport(null)
      setDataNotice(`Importados: ${result.imported}; ignorados: ${result.skipped}.`)
    } catch (e) {
      setDataNotice((e as Error).message || 'Falha na importação. Verifique se o ficheiro .ics é válido.')
    }
  }

  const pick = () => {
    const input = document.createElement('input')
    input.type = 'file'
    input.accept = 'image/png,image/jpeg,image/webp,image/gif'
    input.onchange = () => {
      const chosen = input.files?.[0]
      if (chosen) { setError(null); setFile(chosen) }
    }
    input.click()
  }

  return (
    <>
    <div className="settings-card">
      <h2>Fotografia de perfil</h2>
      <p className="settings-sub">Adicione uma fotografia apresentada junto à sua conta.</p>

      <div className="avatar-edit">
        <div className="avatar-with-badge">
          {shownAvatar ? (
            <img className="avatar-preview" src={shownAvatar} alt="" />
          ) : (
            <span className="avatar-preview avatar-fallback">{initial}</span>
          )}
          <button type="button" className="avatar-cam" onClick={pick} aria-label="Escolher imagem">
            <CameraIcon />
          </button>
        </div>

        <div className="avatar-side">
          <div className="avatar-actions">
            <button type="button" className="link-btn" onClick={pick}>
              Escolher imagem
            </button>
            <button
              type="button"
              className="btn-primary"
              onClick={() => file && uploadMut.mutate(file)}
              disabled={!file || uploadMut.isPending}
            >
              {uploadMut.isPending ? 'A guardar…' : 'Guardar'}
            </button>
            {profile?.avatarDataUrl && !file && (
              <button type="button" className="btn-ghost" onClick={() => removeMut.mutate()} disabled={removeMut.isPending}>
                Remover
              </button>
            )}
          </div>
          <p className="field-hint">PNG, JPEG, WEBP ou GIF — até 3 MB.</p>
          {error && <p className="error">{error}</p>}
        </div>
      </div>

      <div className="settings-divider" />

      <div className="settings-rows">
        <div className="settings-row">
          <span className="settings-row-label">Email</span>
          <span className="settings-row-value">{profile?.email}</span>
        </div>
      </div>
    </div>

    <AppearanceCard />

    <div className="settings-card">
      <h2>Apresentação</h2>
      <p className="settings-sub">Formato das datas e horas no calendário, agenda, pesquisa e relógio do cabeçalho.</p>
      <label className="toggle">
        <input type="checkbox" checked={!hour12} onChange={(e) => setHour12(!e.target.checked)} />
        <span>24-hour time (13:00 instead of 1:00 PM)</span>
      </label>

      <p className="settings-sub settings-sub-spaced">A semana começa em</p>
      <div className="segmented" role="radiogroup" aria-label="A semana começa em">
        {WEEK_START_OPTIONS.map((opt) => (
          <button
            key={opt.label}
            type="button"
            role="radio"
            aria-checked={weekStart === opt.value}
            className={weekStart === opt.value ? 'active' : ''}
            onClick={() => setWeekStart(opt.value)}
          >
            {opt.label}
          </button>
        ))}
      </div>
      <p className="settings-hint">
        {weekStart === null
          ? `Segue o navegador — atualmente ${firstDay === 0 ? 'Domingo' : 'Segunda-feira'}.`
          : 'Aplica-se à grelha do calendário e ao seletor de datas.'}
      </p>
    </div>

    <NotificationsCard />

    <div className="settings-card">
      <h2>Importar e exportar</h2>
      <p className="settings-sub">Importe e exporte eventos e tarefas no formato iCalendar (.ics).</p>
      <div className="data-actions">
        <button type="button" className="btn-ghost" onClick={handleExport}>
          Exportar .ics
        </button>
        <button type="button" className="btn-ghost" onClick={handleImport}>
          Importar .ics
        </button>
      </div>

      {exportSel && (
        <div className="io-panel">
          <span className="io-panel-label">Que calendários pretende incluir no ficheiro?</span>
          <div className="io-cals">
            {calendars.filter((c) => !c.accessRole || c.accessRole === 'owner').map((c) => {
              const on = exportSel.includes(c.id)
              return (
                <button
                  key={c.id}
                  type="button"
                  className="io-cal-toggle"
                  onClick={() =>
                    setExportSel(on ? exportSel.filter((id) => id !== c.id) : [...exportSel, c.id])
                  }
                >
                  <span className={'cal-check' + (on ? ' on' : '')} />
                  {c.name}
                </button>
              )
            })}
          </div>
          <div className="io-actions">
            <button type="button" className="btn-primary" onClick={doExport} disabled={exportSel.length === 0}>
              Descarregar .ics
            </button>
            <button type="button" className="btn-ghost" onClick={() => setExportSel(null)}>
              Cancelar
            </button>
          </div>
        </div>
      )}

      {pendingImport && (
        <div className="io-panel">
          <span className="io-panel-label">Importar «{pendingImport.name}» para</span>
          <div className="io-import-grid">
            <div className="field">
              <label htmlFor="io-target">Calendário</label>
              <select id="io-target" value={importTarget} onChange={(e) => setImportTarget(e.target.value)}>
                {calendars.filter((c) => !c.subscription && (!c.accessRole || c.accessRole === 'owner')).map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.name}
                  </option>
                ))}
                <option value="new">Novo calendário…</option>
              </select>
            </div>
            {importTarget === 'new' && (
              <div className="field">
                <label htmlFor="io-new-name">Nome</label>
                <input
                  id="io-new-name"
                  value={importNewName}
                  maxLength={200}
                  placeholder="Nome do calendário"
                  onChange={(e) => setImportNewName(e.target.value)}
                />
              </div>
            )}
            {importTarget === 'new' && (
              <div className="field">
                <label htmlFor="io-new-category">Categoria</label>
                <CategoryPicker
                  id="io-new-category"
                  value={importCategoryId}
                  onChange={setImportCategoryId}
                  suggestedName={importNewName}
                />
              </div>
            )}
          </div>
          {importTarget === 'new' ? (
            <p className="field-hint">Os eventos importados sem categoria recebem esta categoria.</p>
          ) : (
            (() => {
              const target = calendars.find((c) => c.id === importTarget)
              const inherited = categories.find((c) => c.id === target?.defaultCategoryId)
              return inherited ? (
                <p className="field-hint">Os eventos sem categoria serão apresentados como «{inherited.name}».</p>
              ) : null
            })()
          )}
          <div className="io-actions">
            <button
              type="button"
              className="btn-primary"
              onClick={doImport}
              disabled={importTarget === 'new' && !importNewName.trim()}
            >
              Importar
            </button>
            <button type="button" className="btn-ghost" onClick={() => setPendingImport(null)}>
              Cancelar
            </button>
          </div>
        </div>
      )}

      {dataNotice && <p className="field-hint">{dataNotice}</p>}
    </div>
    </>
  )
}

/** Manage the user's calendars: rename inline, create new ones, delete (with their events). */
function CalendarsSection() {
  const queryClient = useQueryClient()
  const { data: calendars = [] } = useQuery({ queryKey: ['calendars'], queryFn: listCalendars })
  const [adding, setAdding] = useState(false)
  const [newName, setNewName] = useState('')
  const [notice, setNotice] = useState<string | null>(null)

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ['calendars'] })
    queryClient.invalidateQueries({ queryKey: ['events'] })
  }
  const [newCategoryId, setNewCategoryId] = useState<string | null>(null)
  const createMut = useMutation({
    mutationFn: (name: string) => createCalendar(name, newCategoryId),
    onSuccess: () => { setNewName(''); setNewCategoryId(null); setAdding(false); setNotice(null); refresh() },
    onError: (e) => setNotice((e as Error).message),
  })
  const categoryMut = useMutation({
    mutationFn: (v: { id: string; categoryId: string | null }) => setCalendarCategory(v.id, v.categoryId),
    onSuccess: () => {
      setNotice(null)
      refresh()
      queryClient.invalidateQueries({ queryKey: ['categories'] }) // their counts include inherited events
    },
    onError: (e) => setNotice((e as Error).message),
  })
  const remindersMut = useMutation({
    mutationFn: (v: { id: string; reminders: ReminderDefault[] }) => setCalendarReminders(v.id, v.reminders),
    onSuccess: () => { setNotice(null); queryClient.invalidateQueries({ queryKey: ['calendars'] }) },
    onError: (e) => setNotice((e as Error).message),
  })
  const renameMut = useMutation({
    mutationFn: (v: { id: string; name: string }) => renameCalendar(v.id, v.name),
    onSuccess: () => { setNotice(null); refresh() },
    onError: (e) => setNotice((e as Error).message),
  })
  const deleteMut = useMutation({
    mutationFn: (id: string) => deleteCalendar(id),
    onSuccess: () => { setNotice(null); refresh() },
    onError: (e) => setNotice((e as Error).message),
  })

  const refreshMut = useMutation({
    mutationFn: (id: string) => refreshCalendar(id),
    onSuccess: () => { setNotice(null); refresh() },
    onError: (e) => setNotice((e as Error).message),
  })
  const intervalMut = useMutation({
    mutationFn: (v: { id: string; minutes: number }) => setRefreshInterval(v.id, v.minutes),
    onSuccess: () => { setNotice(null); queryClient.invalidateQueries({ queryKey: ['calendars'] }) },
    onError: (e) => setNotice((e as Error).message),
  })
  const ownCalendars = calendars.filter((c) => !c.subscription && (!c.accessRole || c.accessRole === 'owner')).length
  const [confirmTranslate, setConfirmTranslate] = useState(false)
  const personal = calendars.find(c => (!c.accessRole || c.accessRole === 'owner') && !c.subscription && c.name === 'Personal')
  const canTranslate = personal && !calendars.some(c => (!c.accessRole || c.accessRole === 'owner') && c.name.toLowerCase() === 'pessoal')


  const [confirmDelete, setConfirmDelete] = useState<CalendarDto | null>(null)
  const confirmMessage = (c: CalendarDto) => {
    const events = c.eventCount === 1 ? 'o seu evento' : `os seus ${c.eventCount} eventos`
    return `Eliminar «${c.name}» e ${events}? Esta ação é irreversível.`
  }

  return (
    <div className="settings-card">
      <h2>Calendários</h2>
      <p className="settings-sub">
        Organize a agenda em calendários separados, por exemplo, Pessoal e Trabalho. Cada calendário é sincronizado separadamente por CalDAV. A categoria predefinida atribui a sua cor aos eventos sem categoria; os
        lembretes predefinidos são aplicados aos novos eventos com hora. Subscreva um calendário
        publicado, como feriados ou a agenda de uma equipa, para o consultar atualizado e apenas em leitura.
      </p>

      {canTranslate && (
        <div className="modal-actions">
          <button type="button" className="btn-ghost" disabled={renameMut.isPending} onClick={() => setConfirmTranslate(true)}>Traduzir calendário predefinido</button>
        </div>
      )}
      {confirmTranslate && personal && (
        <ConfirmDialog title="Traduzir nome do calendário" message="Alterar o nome Personal para Pessoal? Os eventos e as permissões de partilha mantêm-se." confirmLabel="Traduzir"
          onClose={() => setConfirmTranslate(false)} onConfirm={() => { setConfirmTranslate(false); renameMut.mutate({ id: personal.id, name: 'Pessoal' }) }} />
      )}

      <ul className="cal-list">
        {calendars.map((c) => (
          <CalendarRow
            key={c.id}
            calendar={c}
            onRename={(name) => renameMut.mutate({ id: c.id, name })}
            onCategory={(categoryId) => categoryMut.mutate({ id: c.id, categoryId })}
            onReminders={(reminders) => remindersMut.mutate({ id: c.id, reminders })}
            onDelete={() => setConfirmDelete(c)}
            canDelete={(!c.accessRole || c.accessRole === 'owner') && (!!c.subscription || ownCalendars > 1)}
            onRefresh={() => refreshMut.mutate(c.id)}
            refreshing={refreshMut.isPending && refreshMut.variables === c.id}
            onInterval={(minutes) => intervalMut.mutate({ id: c.id, minutes })}
          />
        ))}
      </ul>

      {confirmDelete && (
        <ConfirmDialog
          title="Eliminar calendário"
          message={confirmMessage(confirmDelete)}
          confirmLabel="Eliminar calendário"
          onConfirm={() => {
            deleteMut.mutate(confirmDelete.id)
            setConfirmDelete(null)
          }}
          onClose={() => setConfirmDelete(null)}
        />
      )}

      {adding ? (
        <form
          className="cal-add-row"
          onSubmit={(e) => {
            e.preventDefault()
            if (newName.trim()) createMut.mutate(newName.trim())
          }}
        >
          <span className="cal-tile cal-tile-new" aria-hidden="true">
            {(newName.trim()[0] ?? '+').toUpperCase()}
          </span>
          {/* eslint-disable-next-line jsx-a11y/no-autofocus */}
          <input
            value={newName}
            autoFocus
            placeholder="Nome do calendário"
            maxLength={200}
            onChange={(e) => setNewName(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Escape') {
                setAdding(false)
                setNewName('')
              }
            }}
          />
          <CategoryPicker
            value={newCategoryId}
            onChange={setNewCategoryId}
            suggestedName={newName}
            emptyLabel="Sem categoria predefinida"
            ariaLabel="Categoria predefinida"
          />
          <button type="submit" className="btn-primary" disabled={!newName.trim() || createMut.isPending}>
            Adicionar
          </button>
          <button type="button" className="btn-ghost" onClick={() => { setAdding(false); setNewName(''); setNewCategoryId(null) }}>
            Cancelar
          </button>
        </form>
      ) : (
        <span className="cal-add-buttons">
          <button type="button" className="cal-add" onClick={() => setAdding(true)}>
            ＋ New calendar
          </button>
          <SubscribeForm onDone={refresh} />
        </span>
      )}

      {notice && <p className="error">{notice}</p>}
    </div>
  )
}

/** "Subscribe to a calendar": a feed URL (https or webcal), an optional name, how often to refresh. */
function SubscribeForm({ onDone }: { onDone: () => void }) {
  const [open, setOpen] = useState(false)
  const [url, setUrl] = useState('')
  const [name, setName] = useState('')
  const [minutes, setMinutes] = useState(360)
  const [categoryId, setCategoryId] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const mut = useMutation({
    mutationFn: () => subscribeCalendar({ url: url.trim(), name: name.trim() || null, refreshMinutes: minutes, defaultCategoryId: categoryId }),
    onSuccess: () => {
      setOpen(false)
      setUrl('')
      setName('')
      setCategoryId(null)
      setError(null)
      onDone()
    },
    onError: (e) => setError((e as Error).message),
  })

  if (!open) {
    return (
      <button type="button" className="cal-add" onClick={() => setOpen(true)}>
        ＋ Subscrever um calendário
      </button>
    )
  }
  return (
    <form
      className="cal-subscribe"
      onSubmit={(e) => {
        e.preventDefault()
        if (url.trim()) mut.mutate()
      }}
    >
      {/* eslint-disable-next-line jsx-a11y/no-autofocus */}
      <input
        type="url"
        value={url}
        autoFocus
        inputMode="url"
        placeholder="https://… ou webcal://… (.ics)"
        aria-label="Endereço do calendário"
        maxLength={2000}
        onChange={(e) => setUrl(e.target.value)}
      />
      <input value={name} placeholder="Nome (opcional)" aria-label="Nome" maxLength={200} onChange={(e) => setName(e.target.value)} />
      <select className="form-select" aria-label="Atualizar" value={minutes} onChange={(e) => setMinutes(Number(e.target.value))}>
        {REFRESH_CHOICES.map((r) => (
          <option key={r.minutes} value={r.minutes}>
            {r.label}
          </option>
        ))}
      </select>
      <CategoryPicker value={categoryId} onChange={setCategoryId} suggestedName={name} emptyLabel="Sem categoria" ariaLabel="Categoria" />
      <span className="cal-subscribe-actions">
        <button type="submit" className="btn-primary" disabled={!url.trim() || mut.isPending}>
          {mut.isPending ? 'A subscrever…' : 'Subscrever'}
        </button>
        <button type="button" className="btn-ghost" onClick={() => { setOpen(false); setError(null) }}>
          Cancelar
        </button>
      </span>
      {error && <p className="error">{error}</p>}
      <p className="field-hint">
        Endereço de um calendário publicado (.ics), por exemplo, feriados ou o endereço privado do Google Calendar. É apenas de leitura e atualiza-se automaticamente.
      </p>
    </form>
  )
}

/** One calendar in the list: gradient initial tile, name (click ✎ to rename), count, quiet delete. */
function CalendarRow({
  calendar,
  onRename,
  onCategory,
  onReminders,
  onDelete,
  canDelete,
  onRefresh,
  refreshing,
  onInterval,
}: {
  calendar: CalendarDto
  onRename: (name: string) => void
  /** Sets the category this calendar's events take when they have none of their own. */
  onCategory: (categoryId: string | null) => void
  /** Sets the reminders a new timed appointment in this calendar starts with. */
  onReminders: (reminders: ReminderDefault[]) => void
  onDelete: () => void
  canDelete: boolean
  onRefresh: () => void
  refreshing: boolean
  onInterval: (minutes: number) => void
}) {
  const [editing, setEditing] = useState(false)
  const [name, setName] = useState(calendar.name)
  const sub = calendar.subscription
  const shared = calendar.accessRole === 'reader' || calendar.accessRole === 'editor'

  const commit = () => {
    setEditing(false)
    const trimmed = name.trim()
    if (!trimmed || trimmed === calendar.name) {
      setName(calendar.name) // nothing to save (and never blank a name)
    } else {
      onRename(trimmed)
    }
  }

  const initial = (calendar.name.trim()[0] ?? '?').toUpperCase()
  const count = calendar.eventCount === 1 ? '1 evento' : `${calendar.eventCount} eventos`

  if (shared) return (
    <li className="cal-item">
      <span className="cal-tile" aria-hidden="true">{initial}</span>
      <span className="cal-item-body">
        <span className="cal-item-name">{calendar.name}</span>
        <span className="cal-item-meta">{count} · Partilhado consigo · {calendar.accessRole === 'editor' ? 'Pode editar' : 'Apenas leitura'}</span>
      </span>
    </li>
  )

  return (
    <li className="cal-item">
      <span className="cal-tile" aria-hidden="true">{initial}</span>

      <div className="cal-item-body">
        {editing ? (
          // eslint-disable-next-line jsx-a11y/no-autofocus
          <input
            className="cal-item-rename"
            value={name}
            autoFocus
            maxLength={200}
            aria-label={`Alterar nome de ${calendar.name}`}
            onChange={(e) => setName(e.target.value)}
            onBlur={commit}
            onKeyDown={(e) => {
              if (e.key === 'Enter') commit()
              if (e.key === 'Escape') {
                setName(calendar.name)
                setEditing(false)
              }
            }}
          />
        ) : (
          <span className="cal-item-name">{calendar.name}</span>
        )}
        <span className="cal-item-meta">{count}</span>
        <CategoryPicker
          value={calendar.defaultCategoryId ?? null}
          onChange={onCategory}
          suggestedName={calendar.name}
          emptyLabel="Sem categoria predefinida"
          ariaLabel={`Categoria predefinida de ${calendar.name}`}
        />
        {sub ? (
          <span className="cal-sub">
            <span className="cal-sub-url" title={sub.url}>
              Subscrito de {sub.url}
            </span>
            <span className={'cal-sub-status' + (sub.lastError ? ' is-error' : '')}>
              {sub.lastError
                ? sub.lastError
                : sub.lastFetched
                  ? `Atualizado ${formatRelative(new Date(sub.lastFetched))}`
                  : 'Ainda não sincronizado'}
            </span>
            <span className="cal-sub-actions">
              <select
                className="form-select"
                aria-label={`Intervalo de atualização de ${calendar.name}`}
                value={Number(sub.refreshMinutes)}
                onChange={(e) => onInterval(Number(e.target.value))}
              >
                {REFRESH_CHOICES.map((r) => (
                  <option key={r.minutes} value={r.minutes}>
                    {r.label}
                  </option>
                ))}
              </select>
              <button type="button" className="btn-ghost" onClick={onRefresh} disabled={refreshing}>
                {refreshing ? 'A atualizar…' : 'Atualizar agora'}
              </button>
            </span>
          </span>
        ) : (
          <>
            <DefaultRemindersEditor calendar={calendar} onChange={onReminders} />
            <CalendarSharing calendarId={calendar.id} />
          </>
        )}
      </div>

      <span className="cal-item-actions">
        {!editing && (
          <button type="button" className="cal-item-action" onClick={() => setEditing(true)} aria-label={`Alterar nome de ${calendar.name}`} title="Alterar nome">
            ✎
          </button>
        )}
        <button
          type="button"
          className="cal-item-action danger"
          onClick={onDelete}
          disabled={!canDelete}
          aria-label={`Eliminar ${calendar.name}`}
          title={canDelete ? (sub ? 'Cancelar subscrição' : 'Eliminar') : "Não pode eliminar o último calendário."}
        >
          ✕
        </button>
      </span>
    </li>
  )
}


/** Theme and the two main colors. Every choice applies at once and follows the user to other devices. */
function AppearanceCard() {
  const { appearance, setAppearance } = useAppearance()
  const theme = THEMES.find((t) => t.id === appearance.theme)!
  const chooseTheme = (id: ThemeId) => setAppearance({ ...appearance, theme: id })
  const customized = appearance.accent !== null || appearance.highlight !== null

  return (
    <div className="settings-card">
      <h2>Aspeto</h2>
      <p className="settings-sub">Escolha um tema e personalize as cores. As alterações são aplicadas de imediato e sincronizadas com os restantes dispositivos.</p>

      <div className="theme-grid" role="radiogroup" aria-label="Tema">
        {THEMES.map((t) => {
          const accent = appearance.theme === t.id ? (appearance.accent ?? t.accent) : t.accent
          const highlight = appearance.theme === t.id ? (appearance.highlight ?? t.highlight) : t.highlight
          return (
            <button
              key={t.id}
              type="button"
              role="radio"
              aria-checked={appearance.theme === t.id}
              className={'theme-tile' + (appearance.theme === t.id ? ' active' : '')}
              onClick={() => chooseTheme(t.id)}
            >
              <span className="theme-preview" aria-hidden="true" style={{ background: t.bg, borderColor: t.hairline }}>
                <span className="theme-preview-bar" style={{ background: t.surface, borderColor: t.hairline }}>
                  <span style={{ background: `linear-gradient(115deg, ${accent}, ${highlight})` }} />
                </span>
                <span className="theme-preview-grid">
                  <span className="theme-preview-event" style={{ background: `${accent}2e`, borderColor: accent }} />
                  <span className="theme-preview-event is-short" style={{ background: `${highlight}2e`, borderColor: highlight }} />
                  <span className="theme-preview-now" style={{ background: highlight }} />
                  <span className="theme-preview-line" style={{ background: t.textDim }} />
                  <span className="theme-preview-line is-short" style={{ background: t.textDim }} />
                </span>
              </span>
              <span className="theme-name">{t.name}</span>
              <span className="theme-desc">{t.description}</span>
            </button>
          )
        })}
      </div>

      <ColorChoice
        label="Cor principal"
        hint="Buttons, links, focus and today."
        value={appearance.accent}
        themeColor={theme.accent}
        onChange={(accent) => setAppearance({ ...appearance, accent })}
      />
      <ColorChoice
        label="Cor de destaque"
        hint="Linha da hora atual, seleções e cor final do gradiente."
        value={appearance.highlight}
        themeColor={theme.highlight}
        onChange={(highlight) => setAppearance({ ...appearance, highlight })}
      />

      {customized && (
        <button type="button" className="btn-ghost theme-reset" onClick={() => setAppearance({ ...appearance, accent: null, highlight: null })}>
          Use {theme.name}&rsquo;s own colors
        </button>
      )}
    </div>
  )
}

/** One main color: the theme's own, a preset, or any color from the picker. */
function ColorChoice({
  label,
  hint,
  value,
  themeColor,
  onChange,
}: {
  label: string
  hint: string
  /** The user's color, or null for the theme's own. */
  value: string | null
  themeColor: string
  onChange: (color: string | null) => void
}) {
  const current = value ?? themeColor
  const custom = value !== null && !COLOR_PRESETS.includes(value)
  return (
    <div className="color-choice">
      <div className="color-choice-head">
        <span className="color-choice-label">{label}</span>
        <span className="settings-hint">{hint}</span>
      </div>
      <div className="swatches" role="radiogroup" aria-label={`${label} color`}>
        <button
          type="button"
          role="radio"
          aria-checked={value === null}
          className={'swatch swatch-theme' + (value === null ? ' active' : '')}
          style={{ ['--sw']: themeColor } as React.CSSProperties}
          title="Cor original do tema"
          onClick={() => onChange(null)}
        >
          <span className="sr-only">Cor original do tema</span>
        </button>
        <span className="swatch-sep" aria-hidden="true" />
        {COLOR_PRESETS.map((c) => (
          <button
            key={c}
            type="button"
            role="radio"
            aria-checked={value === c}
            className={'swatch' + (value === c ? ' active' : '')}
            style={{ ['--sw']: c } as React.CSSProperties}
            title={c}
            onClick={() => onChange(c)}
          >
            <span className="sr-only">{c}</span>
          </button>
        ))}
        <label className={'swatch swatch-custom' + (custom ? ' active' : '')} style={{ ['--sw']: current } as React.CSSProperties} title="Qualquer cor">
          <span className="sr-only">Qualquer cor de {label.toLowerCase()}</span>
          <input type="color" value={current} onChange={(e) => onChange(e.target.value.toLowerCase())} />
        </label>
      </div>
    </div>
  )
}

/** A calendar's default reminders: chips to adjust or remove, and one to add. */
function DefaultRemindersEditor({ calendar, onChange }: { calendar: CalendarDto; onChange: (r: ReminderDefault[]) => void }) {
  const reminders: ReminderDefault[] = (calendar.defaultReminders ?? []).map((r) => ({
    minutesBefore: Number(r.minutesBefore),
    channel: r.channel,
  }))
  const update = (i: number, patch: Partial<ReminderDefault>) =>
    onChange(reminders.map((r, idx) => (idx === i ? { ...r, ...patch } : r)))
  return (
    <span className="form-chips cal-reminders" role="group" aria-label={`Lembretes predefinidos de ${calendar.name}`}>
      {reminders.map((r, i) => (
        <span className="reminder-chip" key={`${r.minutesBefore}:${r.channel}`}>
          <select value={r.minutesBefore} aria-label="Quando" onChange={(e) => update(i, { minutesBefore: Number(e.target.value) })}>
            {!REMINDER_OFFSETS.some((p) => p.value === r.minutesBefore) && (
              <option value={r.minutesBefore}>{r.minutesBefore} min before</option>
            )}
            {REMINDER_OFFSETS.map((p) => (
              <option key={p.value} value={p.value}>{p.short}</option>
            ))}
          </select>
          <span aria-hidden="true">·</span>
          <select value={r.channel} aria-label="Envio" title="Notificação: neste navegador e na aplicação móvel. Email: enviado pelo servidor." onChange={(e) => update(i, { channel: e.target.value })}>
            <option value="Email">Email</option>
            <option value="WebPush">Notificação</option>
          </select>
          <button type="button" className="reminder-chip-remove" aria-label="Remover lembrete predefinido" onClick={() => onChange(reminders.filter((_, idx) => idx !== i))}>
            ✕
          </button>
        </span>
      ))}
      {reminders.length < 5 && (
        <button
          type="button"
          className="form-link"
          onClick={() => {
            const unused = REMINDER_OFFSETS.find((o) => o.value >= 15 && !reminders.some((r) => r.minutesBefore === o.value))
            onChange([...reminders, { minutesBefore: unused?.value ?? 15, channel: 'Email' }])
          }}
        >
          {reminders.length ? '+ Adicionar' : '+ Lembrete predefinido'}
        </button>
      )}
    </span>
  )
}

/** Manage the user's categories: the named colors appointments take their color from. */
function CategoriesSection() {
  const queryClient = useQueryClient()
  const { data: categories = [] } = useQuery({ queryKey: ['categories'], queryFn: listCategories })
  const [adding, setAdding] = useState(false)
  const [newName, setNewName] = useState('')
  const [newColor, setNewColor] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)

  const [confirmTranslate, setConfirmTranslate] = useState(false)
  const defaultNames: Record<string, string> = { Personal: 'Pessoal', Family: 'Família', Important: 'Importante', Work: 'Trabalho' }
  const translations = categories.flatMap(c => {
    const name = defaultNames[c.name]
    return name && !categories.some(other => other.name.toLowerCase() === name.toLowerCase()) ? [{ id: c.id, name, color: c.color, old: c.name }] : []
  })
  const translateMut = useMutation({
    mutationFn: async () => {
      for (const { id, name, color } of translations) await updateCategory(id, name, color)
    },
    onSettled: () => { void queryClient.invalidateQueries({ queryKey: ['categories'] }); void queryClient.invalidateQueries({ queryKey: ['events'] }) },
    onSuccess: () => setNotice('Nomes das categorias traduzidos.'),
    onError: (e) => setNotice((e as Error).message),
  })

  const nextColor = () => nextCategoryColor(categories.length)

  const refresh = () => {
    queryClient.invalidateQueries({ queryKey: ['categories'] })
    queryClient.invalidateQueries({ queryKey: ['events'] })
  }
  const createMut = useMutation({
    mutationFn: (v: { name: string; color: string }) => createCategory(v.name, v.color),
    onSuccess: () => { setNewName(''); setNewColor(null); setAdding(false); setNotice(null); refresh() },
    onError: (e) => setNotice((e as Error).message),
  })
  const updateMut = useMutation({
    mutationFn: (v: { id: string; name: string; color: string }) => updateCategory(v.id, v.name, v.color),
    onSuccess: () => { setNotice(null); refresh() },
    onError: (e) => setNotice((e as Error).message),
  })
  const deleteMut = useMutation({
    mutationFn: (id: string) => deleteCategory(id),
    onSuccess: () => { setNotice(null); refresh() },
    onError: (e) => setNotice((e as Error).message),
  })

  const [confirmDelete, setConfirmDelete] = useState<CategoryDto | null>(null)
  const confirmMessage = (c: CategoryDto) => {
    const count = Number(c.eventCount)
    if (count === 0) return `Eliminar a categoria «${c.name}»?`
    const events = count === 1 ? 'O seu evento' : `Os seus ${count} eventos`
    return `Eliminar a categoria «${c.name}»? ${events} serão mantidos, sem categoria e com a cor predefinida.`
  }

  return (
    <div className="settings-card">
      <h2>Categorias</h2>
      <p className="settings-sub">
        As categorias identificam os eventos por cor, por exemplo, Trabalho, Família ou Desporto. Alterar a cor afeta todos os eventos da categoria. As categorias são sincronizadas através da propriedade CATEGORIES do iCalendar.
      </p>

      {translations.length > 0 && (
        <div className="modal-actions">
          <button type="button" className="btn-ghost" disabled={translateMut.isPending} onClick={() => setConfirmTranslate(true)}>Traduzir categorias predefinidas</button>
        </div>
      )}
      {confirmTranslate && (
        <ConfirmDialog title="Traduzir nomes das categorias" message={translations.map(t => t.old + ' → ' + t.name).join('; ') + '. Os eventos e as cores mantêm-se.'} confirmLabel="Traduzir"
          onClose={() => setConfirmTranslate(false)} onConfirm={() => { setConfirmTranslate(false); translateMut.mutate() }} />
      )}

      <ul className="cal-list">
        {categories.map((c) => (
          <CategoryRow
            key={c.id}
            category={c}
            onSave={(name, color) => updateMut.mutate({ id: c.id, name, color })}
            onDelete={() => setConfirmDelete(c)}
          />
        ))}
      </ul>

      {confirmDelete && (
        <ConfirmDialog
          title="Eliminar categoria"
          message={confirmMessage(confirmDelete)}
          confirmLabel="Eliminar categoria"
          onConfirm={() => {
            deleteMut.mutate(confirmDelete.id)
            setConfirmDelete(null)
          }}
          onClose={() => setConfirmDelete(null)}
        />
      )}

      {adding ? (
        <form
          className="cal-add-row"
          onSubmit={(e) => {
            e.preventDefault()
            if (newName.trim()) createMut.mutate({ name: newName.trim(), color: newColor ?? nextColor() })
          }}
        >
          <label className="category-dot-pick" style={{ ['--sw']: newColor ?? nextColor() } as React.CSSProperties} title="Escolher cor">
            <input type="color" value={newColor ?? nextColor()} onChange={(e) => setNewColor(e.target.value)} />
          </label>
          {/* eslint-disable-next-line jsx-a11y/no-autofocus */}
          <input
            value={newName}
            autoFocus
            placeholder="Nome da categoria"
            maxLength={100}
            onChange={(e) => setNewName(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Escape') {
                setAdding(false)
                setNewName('')
                setNewColor(null)
              }
            }}
          />
          <button type="submit" className="btn-primary" disabled={!newName.trim() || createMut.isPending}>
            Adicionar
          </button>
          <button type="button" className="btn-ghost" onClick={() => { setAdding(false); setNewName(''); setNewColor(null) }}>
            Cancelar
          </button>
        </form>
      ) : (
        <button type="button" className="cal-add" onClick={() => setAdding(true)}>
          ＋ New category
        </button>
      )}

      {notice && <p className="error">{notice}</p>}
    </div>
  )
}

/** One category in the list: color dot (click to recolor), name (✎ to rename), count, delete. */
function CategoryRow({
  category,
  onSave,
  onDelete,
}: {
  category: CategoryDto
  onSave: (name: string, color: string) => void
  onDelete: () => void
}) {
  const [editing, setEditing] = useState(false)
  const [name, setName] = useState(category.name)

  const commit = () => {
    setEditing(false)
    const trimmed = name.trim()
    if (!trimmed || trimmed === category.name) {
      setName(category.name) // nothing to save (and never blank a name)
    } else {
      onSave(trimmed, category.color)
    }
  }

  const count = category.eventCount === 1 ? '1 evento' : `${category.eventCount} eventos`

  return (
    <li className="cal-item">
      <label
        className="category-dot-pick"
        style={{ ['--sw']: category.color } as React.CSSProperties}
        title={`Alterar cor de ${category.name}`}
      >
        <input
          type="color"
          value={category.color}
          onChange={(e) => onSave(category.name, e.target.value)}
        />
      </label>

      <span className="cal-item-body">
        {editing ? (
          // eslint-disable-next-line jsx-a11y/no-autofocus
          <input
            className="cal-item-rename"
            value={name}
            autoFocus
            maxLength={100}
            aria-label={`Alterar nome de ${category.name}`}
            onChange={(e) => setName(e.target.value)}
            onBlur={commit}
            onKeyDown={(e) => {
              if (e.key === 'Enter') commit()
              if (e.key === 'Escape') {
                setName(category.name)
                setEditing(false)
              }
            }}
          />
        ) : (
          <span className="cal-item-name">{category.name}</span>
        )}
        <span className="cal-item-meta">{count}</span>
      </span>

      <span className="cal-item-actions">
        {!editing && (
          <button type="button" className="cal-item-action" onClick={() => setEditing(true)} aria-label={`Alterar nome de ${category.name}`} title="Alterar nome">
            ✎
          </button>
        )}
        <button
          type="button"
          className="cal-item-action danger"
          onClick={onDelete}
          aria-label={`Eliminar ${category.name}`}
          title="Eliminar"
        >
          ✕
        </button>
      </span>
    </li>
  )
}

/**
 * The user's personal email account: the identity appointment invitations are sent from
 * (and, once inbox scanning ships, received into). Password is write-only.
 */
function EmailSection() {
  const queryClient = useQueryClient()
  const { data: account, isLoading } = useQuery({ queryKey: ['mail-account'], queryFn: getMailAccount })

  const [address, setAddress] = useState('')
  const [username, setUsername] = useState('')
  const [password, setPassword] = useState('')
  const [fromAddress, setFromAddress] = useState('')
  const [smtpHost, setSmtpHost] = useState('')
  const [smtpPort, setSmtpPort] = useState(587)
  const [smtpUseSsl, setSmtpUseSsl] = useState(false)
  const [imapHost, setImapHost] = useState('')
  const [imapPort, setImapPort] = useState(993)
  const [imapUseSsl, setImapUseSsl] = useState(true)
  const [scanIntervalMinutes, setScanIntervalMinutes] = useState(5)
  const [loadedFor, setLoadedFor] = useState<string | null>(null)
  const [notice, setNotice] = useState<{ ok: boolean; text: string } | null>(null)

  // Populate the form once the stored account arrives (and again after disconnect).
  const accountKey = account ? account.address : account === null ? '' : 'loading'
  if (!isLoading && loadedFor !== accountKey) {
    setLoadedFor(accountKey)
    setAddress(account?.address ?? '')
    setUsername(account?.username ?? '')
    setPassword('')
    setFromAddress(account?.fromAddress ?? '')
    setSmtpHost(account?.smtpHost ?? '')
    setSmtpPort(Number(account?.smtpPort ?? 587))
    setSmtpUseSsl(account?.smtpUseSsl ?? false)
    setImapHost(account?.imapHost ?? '')
    setImapPort(Number(account?.imapPort ?? 993))
    setImapUseSsl(account?.imapUseSsl ?? true)
    setScanIntervalMinutes(Number(account?.scanIntervalMinutes ?? 5))
  }

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['mail-account'] })
  const saveMut = useMutation({
    mutationFn: saveMailAccount,
    onSuccess: () => { setNotice({ ok: true, text: 'Saved.' }); setPassword(''); refresh() },
    onError: (e) => setNotice({ ok: false, text: (e as Error).message }),
  })
  const testMut = useMutation({
    mutationFn: testMailAccount,
    onSuccess: (r) => setNotice(r.ok ? { ok: true, text: 'Ligação estabelecida.' } : { ok: false, text: r.error ?? 'Falha na ligação.' }),
    onError: (e) => setNotice({ ok: false, text: (e as Error).message }),
  })
  const deleteMut = useMutation({
    mutationFn: deleteMailAccount,
    onSuccess: () => { setNotice({ ok: true, text: 'Disconnected.' }); refresh() },
    onError: (e) => setNotice({ ok: false, text: (e as Error).message }),
  })

  const canSave = address.trim() && smtpHost.trim() && username.trim() && (password || account?.hasPassword)

  const submit = (e: React.FormEvent) => {
    e.preventDefault()
    if (!canSave) return
    saveMut.mutate({
      address: address.trim(),
      fromAddress: fromAddress.trim() || null,
      smtpHost: smtpHost.trim(),
      smtpPort,
      smtpUseSsl,
      imapHost: imapHost.trim() || null,
      imapPort,
      imapUseSsl,
      scanIntervalMinutes,
      username: username.trim(),
      password: password || null,
    })
  }

  return (
    <>
    <form className="settings-card" onSubmit={submit}>
      <h2>Conta de email</h2>
      <p className="settings-sub">
        Ligue a sua conta de email para enviar convites. As respostas chegam à sua caixa de entrada. A palavra-passe é guardada de forma cifrada no servidor e não volta a ser apresentada.
      </p>

      <div className="mail-group">
        <span className="eyebrow">Conta</span>
        <div className="field">
          <label htmlFor="ma-address">Endereço de email</label>
          <input id="ma-address" type="email" value={address} placeholder="you@example.com" onChange={(e) => setAddress(e.target.value)} />
        </div>
        <div className="field-row">
          <div className="field">
            <label htmlFor="ma-username">Nome de utilizador</label>
            <input id="ma-username" value={username} placeholder="normalmente o próprio endereço" onChange={(e) => setUsername(e.target.value)} />
          </div>
          <div className="field">
            <label htmlFor="ma-password">Palavra-passe</label>
            <input
              id="ma-password"
              type="password"
              value={password}
              placeholder={account?.hasPassword ? '•••••••• (inalterada)' : 'Palavra-passe da conta ou da aplicação'}
              autoComplete="new-password"
              onChange={(e) => setPassword(e.target.value)}
            />
          </div>
        </div>
        <p className="field-hint">
          No Gmail e em muitos fornecedores é necessária uma palavra-passe de aplicação (requer autenticação de dois fatores).
        </p>
        <div className="field">
          <label htmlFor="ma-from">Endereço de envio dos lembretes <span className="field-optional">opcional</span></label>
          <input
            id="ma-from"
            type="text"
            value={fromAddress}
            placeholder={address.trim() || 'noreply@example.com'}
            onChange={(e) => setFromAddress(e.target.value)}
          />
          <p className="field-hint">
            Remetente dos lembretes por email e, futuramente, da recuperação de palavra-passe. Deixe vazio para usar o seu endereço. Os convites usam sempre o seu endereço real. Alguns fornecedores não aceitam remetentes diferentes da conta.
          </p>
        </div>
      </div>

      <div className="mail-group">
        <span className="eyebrow">Envio · SMTP</span>
        <div className="mail-server-row">
          <div className="field">
            <label htmlFor="ma-smtp-host">Servidor</label>
            <input id="ma-smtp-host" value={smtpHost} placeholder="smtp.example.com" onChange={(e) => setSmtpHost(e.target.value)} />
          </div>
          <div className="field">
            <label htmlFor="ma-smtp-port">Porta</label>
            <input id="ma-smtp-port" type="number" min={1} max={65535} value={smtpPort} onChange={(e) => setSmtpPort(Number(e.target.value))} />
          </div>
        </div>
        <label className="toggle">
          <input type="checkbox" checked={smtpUseSsl} onChange={(e) => setSmtpUseSsl(e.target.checked)} />
          <span>TLS implícito (porta 465) — desativado utiliza STARTTLS (porta 587)</span>
        </label>
      </div>

      <div className="mail-group">
        <span className="eyebrow">Receção · IMAP</span>
        <div className="mail-server-row">
          <div className="field">
            <label htmlFor="ma-imap-host">Servidor</label>
            <input id="ma-imap-host" value={imapHost} placeholder="imap.example.com — opcional" onChange={(e) => setImapHost(e.target.value)} />
          </div>
          <div className="field">
            <label htmlFor="ma-imap-port">Porta</label>
            <input id="ma-imap-port" type="number" min={1} max={65535} value={imapPort} onChange={(e) => setImapPort(Number(e.target.value))} />
          </div>
        </div>
        <label className="toggle">
          <input type="checkbox" checked={imapUseSsl} onChange={(e) => setImapUseSsl(e.target.checked)} />
          <span>IMAP sobre TLS (porta 993)</span>
        </label>
        <div className="field mail-scan-field">
          <label htmlFor="ma-scan">Verificar respostas a cada</label>
          <div className="mail-scan-input">
            <input
              id="ma-scan"
              type="number"
              min={1}
              max={1440}
              value={scanIntervalMinutes}
              onChange={(e) => setScanIntervalMinutes(Math.min(1440, Math.max(1, Number(e.target.value) || 1)))}
            />
            <span>minutos</span>
          </div>
        </div>
        <p className="field-hint">
          Quando o IMAP está configurado, a caixa de entrada é consultada neste intervalo para detetar respostas dos convidados e atualizar o evento. As mensagens são apenas lidas, nunca alteradas ou eliminadas.
        </p>
      </div>

      <div className="mail-actions">
        {account && (
          <button type="button" className="btn-danger" onClick={() => deleteMut.mutate()} disabled={deleteMut.isPending}>
            Desligar
          </button>
        )}
        <span className="spacer" />
        <button type="button" className="btn-ghost" onClick={() => testMut.mutate()} disabled={!account || testMut.isPending}>
          {testMut.isPending ? 'A testar…' : 'Testar ligação'}
        </button>
        <button type="submit" className="btn-primary" disabled={!canSave || saveMut.isPending}>
          {saveMut.isPending ? 'A guardar…' : 'Guardar'}
        </button>
      </div>

      {notice && <p className={notice.ok ? 'mail-notice-ok' : 'error'}>{notice.text}</p>}
    </form>
    {account && <OutboxCard />}
    </>
  )
}

/** Sync via CalDAV: shows the per-instance connection details and a client-agnostic walkthrough. */
function SyncSection() {
  const { data: profile } = useQuery({ queryKey: ['profile'], queryFn: getProfile })
  const davUrl = `${window.location.origin}/dav/`
  const [copied, setCopied] = useState<string | null>(null)

  const copy = async (label: string, value: string) => {
    try {
      await navigator.clipboard.writeText(value)
      setCopied(label)
      setTimeout(() => setCopied(null), 1500)
    } catch {
      /* clipboard unavailable (e.g. plain-http origin) — the value is still selectable */
    }
  }

  const row = (label: string, value: string) => (
    <div className="settings-row">
      <span className="settings-row-label">{label}</span>
      <span className="settings-row-value sync-value">{value}</span>
      <button type="button" className="link-btn" onClick={() => copy(label, value)}>
        {copied === label ? 'Copiado ✓' : 'Copiar'}
      </button>
    </div>
  )

  return (
    <>
      <div className="settings-card">
        <h2>Sincronizar o calendário</h2>
        <p className="settings-sub">
          O 24seven utiliza <strong>CalDAV</strong>, um protocolo aberto para sincronizar calendários. As alterações em calendários próprios são sincronizadas nos dois sentidos; os calendários partilhados podem ter acesso limitado.
        </p>

        <div className="settings-rows">
          {row('Endereço do servidor', davUrl)}
          {profile?.email && row('Nome de utilizador', profile.email)}
          <div className="settings-row">
            <span className="settings-row-label">Palavra-passe</span>
            <span className="settings-row-value">a palavra-passe da sua conta 24seven</span>
          </div>
        </div>
      </div>

      <div className="settings-card">
        <h2>Ligar um cliente CalDAV</h2>
        <ol className="sync-steps">
          <li>Na sua aplicação de calendário (ou de sincronização), adicione uma <strong>conta CalDAV</strong>.</li>
          <li>
            Introduza o endereço do servidor e o nome de utilizador acima. Alguns clientes detetam o servidor automaticamente pelo nome do domínio.
          </li>
          <li>Introduza a palavra-passe do 24seven.</li>
          <li>Ative o calendário pretendido e conceda as permissões solicitadas.</li>
          <li>Os eventos aparecem no cliente. As alterações autorizadas são sincronizadas com o servidor.</li>
        </ol>
        <p className="field-hint">
          Nota: em HTTP, a palavra-passe pode circular sem cifragem. Configure HTTPS para o acesso fora da rede local.
        </p>
      </div>
    </>
  )
}

/** A single third-party dependency shown on the About page. */
type Library = { name: string; license: string; url: string }

// Curated list of the *major* libraries CalendarIT is built on — hand-maintained, not generated,
// so it stays to the handful that matter rather than every transitive dependency. Keep in sync
// with web/package.json and the backend .csproj PackageReferences when a headline dep changes.
const FRONTEND_LIBRARIES: readonly Library[] = [
  { name: 'React', license: 'MIT', url: 'https://react.dev' },
  { name: 'FullCalendar', license: 'MIT', url: 'https://fullcalendar.io' },
  { name: 'TanStack Query', license: 'MIT', url: 'https://tanstack.com/query' },
  { name: 'openapi-fetch', license: 'MIT', url: 'https://openapi-ts.dev/openapi-fetch/' },
  { name: 'Vite', license: 'MIT', url: 'https://vite.dev' },
  { name: 'Inter, JetBrains Mono & Space Grotesk (fonts)', license: 'SIL OFL 1.1', url: 'https://fontsource.org' },
]

const BACKEND_LIBRARIES: readonly Library[] = [
  { name: '.NET / ASP.NET Core', license: 'MIT', url: 'https://dotnet.microsoft.com' },
  { name: 'Entity Framework Core', license: 'MIT', url: 'https://learn.microsoft.com/ef/core/' },
  { name: 'Npgsql (EF Core provider)', license: 'PostgreSQL', url: 'https://www.npgsql.org' },
  {
    name: 'ASP.NET Core Identity',
    license: 'MIT',
    url: 'https://learn.microsoft.com/aspnet/core/security/authentication/identity',
  },
  { name: 'Ical.Net', license: 'MIT', url: 'https://github.com/ical-org/ical.net' },
  { name: 'Noda Time', license: 'Apache-2.0', url: 'https://nodatime.org' },
  { name: 'Quartz.NET', license: 'Apache-2.0', url: 'https://www.quartz-scheduler.net' },
  { name: 'MailKit', license: 'MIT', url: 'https://github.com/jstedfast/MailKit' },
  { name: 'Serilog', license: 'Apache-2.0', url: 'https://serilog.net' },
  { name: 'WebPush', license: 'MPL-2.0', url: 'https://github.com/web-push-libs/web-push-csharp' },
]

const REPO_URL = 'https://github.com/Richy1989/24seven'

/** One dependency row: name on the left, license pill + outbound link on the right. */
function LibraryRow({ lib }: { lib: Library }) {
  return (
    <li className="lib-row">
      <a className="lib-name" href={lib.url} target="_blank" rel="noreferrer">
        {lib.name}
        <ExternalIcon />
      </a>
      <span className="license-badge">{lib.license}</span>
    </li>
  )
}

/** About: the project's own name/license plus the major open-source libraries it's built on. */
function AboutSection() {
  return (
    <>
      <div className="settings-card">
        <h2>Sobre o 24seven</h2>
        <p className="settings-sub">Um calendário alojado no seu próprio servidor.</p>

        <div className="settings-rows">
          <div className="settings-row">
            <span className="settings-row-label">Licença</span>
            <span className="settings-row-value">Licença MIT · © 2026 Richy Leopold</span>
          </div>
          <div className="settings-row">
            <span className="settings-row-label">Código-fonte</span>
            <a className="settings-row-value lib-name" href={REPO_URL} target="_blank" rel="noreferrer">
              {REPO_URL.replace('https://', '')}
              <ExternalIcon />
            </a>
          </div>
        </div>
      </div>

      <div className="settings-card">
        <h2>Bibliotecas de código aberto</h2>
        <p className="settings-sub">
          O 24seven utiliza bibliotecas de código aberto. Aqui estão as principais bibliotecas e as respetivas licenças.
        </p>

        <div className="lib-group">
          <span className="eyebrow">Interface Web</span>
          <ul className="lib-list">
            {FRONTEND_LIBRARIES.map((lib) => (
              <LibraryRow key={lib.name} lib={lib} />
            ))}
          </ul>
        </div>

        <div className="lib-group">
          <span className="eyebrow">Servidor</span>
          <ul className="lib-list">
            {BACKEND_LIBRARIES.map((lib) => (
              <LibraryRow key={lib.name} lib={lib} />
            ))}
          </ul>
        </div>
      </div>
    </>
  )
}

const navClass = (active: boolean) => 'settings-nav-item' + (active ? ' active' : '')

/* --- inline icons -------------------------------------------------------- */
const iconProps = { width: 18, height: 18, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', strokeWidth: 2, strokeLinecap: 'round' as const, strokeLinejoin: 'round' as const }

function ChevronLeft() {
  return <svg {...iconProps}><path d="M15 18l-6-6 6-6" /></svg>
}
function UserIcon() {
  return <svg {...iconProps}><path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2" /><circle cx="12" cy="7" r="4" /></svg>
}
function UsersIcon() {
  return <svg {...iconProps}><path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2" /><circle cx="9" cy="7" r="4" /><path d="M23 21v-2a4 4 0 0 0-3-3.87M16 3.13a4 4 0 0 1 0 7.75" /></svg>
}
function ShieldIcon() {
  return <svg {...iconProps}><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" /></svg>
}
function MailIcon() {
  return <svg {...iconProps}><rect x="2" y="4" width="20" height="16" rx="2" /><path d="M22 7l-10 6L2 7" /></svg>
}
function CalendarIcon() {
  return <svg {...iconProps}><rect x="3" y="4" width="18" height="18" rx="2" /><path d="M16 2v4M8 2v4M3 10h18" /></svg>
}
function TagIcon() {
  return <svg {...iconProps}><path d="M20.59 13.41l-7.17 7.17a2 2 0 0 1-2.83 0L2 12V2h10l8.59 8.59a2 2 0 0 1 0 2.82z" /><path d="M7 7h.01" /></svg>
}
function PhoneIcon() {
  return <svg {...iconProps}><rect x="5" y="2" width="14" height="20" rx="2" /><path d="M12 18h.01" /></svg>
}
function SignOutIcon() {
  return <svg {...iconProps}><path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4" /><path d="M16 17l5-5-5-5" /><path d="M21 12H9" /></svg>
}
function InfoIcon() {
  return <svg {...iconProps}><circle cx="12" cy="12" r="10" /><path d="M12 16v-4M12 8h.01" /></svg>
}
function ExternalIcon() {
  return (
    <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6" />
      <path d="M15 3h6v6" />
      <path d="M10 14 21 3" />
    </svg>
  )
}
function CameraIcon() {
  return (
    <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <path d="M23 19a2 2 0 0 1-2 2H3a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4l2-3h6l2 3h4a2 2 0 0 1 2 2z" />
      <circle cx="12" cy="13" r="4" />
    </svg>
  )
}
