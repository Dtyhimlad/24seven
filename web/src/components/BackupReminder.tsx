import { useState } from 'react'
import { exportIcs } from '../api/events'
import { downloadIcs } from '../lib/download'
import { isBackupDue, markBackedUp, snoozeBackupReminder } from '../lib/backupReminder'

/** A slim bar, every 30 days: export everything now (one click), or be asked again in a week. */
export default function BackupReminder({ userKey }: { userKey: string }) {
  const [open, setOpen] = useState(() => isBackupDue(userKey))
  const [failed, setFailed] = useState(false)
  if (!open) return null

  const exportNow = async () => {
    try {
      downloadIcs(await exportIcs())
      markBackedUp(userKey)
      setOpen(false)
    } catch {
      setFailed(true)
    }
  }

  return (
    <div className="backup-bar" role="status">
      <span>{failed ? 'A exportação falhou. Tente novamente ou aceda a Definições → Geral.' : 'Pretende fazer uma cópia de segurança? Exporte todos os calendários para um ficheiro .ics.'}</span>
      <button type="button" className="btn-primary" onClick={exportNow}>
        Exportar agora
      </button>
      <button
        type="button"
        className="btn-ghost"
        onClick={() => {
          snoozeBackupReminder(userKey)
          setOpen(false)
        }}
      >
        Mais tarde
      </button>
    </div>
  )
}
