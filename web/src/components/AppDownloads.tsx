import { useQuery } from '@tanstack/react-query'

type Package = {
  platform: 'windows' | 'android'
  version: string
  filename: string
  bytes: number
  sha256: string
  signed: boolean
}

type Manifest = {
  schema: 1
  version: string
  commit: string
  apps: Package[]
}

export function parseAppManifest(value: unknown): Manifest {
  if (typeof value !== 'object' || value === null) throw new Error('Invalid app manifest')
  const m = value as Partial<Manifest>
  if (m.schema !== 1 || typeof m.version !== 'string' || typeof m.commit !== 'string' || !Array.isArray(m.apps)) {
    throw new Error('Invalid app manifest')
  }
  const seen = new Set<string>()
  for (const p of m.apps) {
    if (!p || (p.platform !== 'windows' && p.platform !== 'android') || seen.has(p.platform) ||
        typeof p.filename !== 'string' || !/^24seven-(windows-x64|android)-[a-zA-Z0-9._-]+\.(exe|zip|apk)$/.test(p.filename) ||
        (p.platform === 'windows' ? !p.filename.startsWith('24seven-windows-x64-') || (!p.filename.endsWith('.zip') && !p.filename.endsWith('.exe')) :
          !p.filename.startsWith('24seven-android-') || !p.filename.endsWith('.apk') || p.signed !== true) ||
        typeof p.version !== 'string' || !Number.isSafeInteger(p.bytes) || p.bytes <= 0 ||
        typeof p.sha256 !== 'string' || !/^[0-9a-f]{64}$/.test(p.sha256) || typeof p.signed !== 'boolean') {
      throw new Error('Invalid app package metadata')
    }
    seen.add(p.platform)
  }
  return m as Manifest
}

export default function AppDownloads() {
  const { data, isPending, isError, refetch } = useQuery({
    queryKey: ['bundled-apps'],
    queryFn: async () => {
      const response = await fetch('/downloads/manifest.json', { cache: 'no-store', credentials: 'same-origin' })
      if (!response.ok) throw new Error('Downloads unavailable')
      return parseAppManifest(await response.json())
    },
    staleTime: 0,
    refetchOnWindowFocus: true,
  })

  return (
    <div className="settings-card">
      <h2>Descarregar aplicações</h2>
      <p>Instale as aplicações incluídas neste servidor. Quando o administrador atualizar o Docker, as novas versões ficam disponíveis aqui.</p>
      {isPending && <p role="status">A verificar as aplicações disponíveis…</p>}
      {isError && <p role="alert">Não foi possível carregar as aplicações. <button className="link-button" onClick={() => void refetch()}>Tentar novamente</button></p>}
      {data && (
        <>
          <p>Versão do servidor: {data.version}{data.commit ? ' · ' + data.commit.slice(0, 12) : ''}</p>
          {(['windows', 'android'] as const).map(platform => {
            const app = data.apps.find(p => p.platform === platform)
            return (
              <section key={platform} className="settings-card" style={{ marginTop: 16 }}>
                <h3>{platform === 'windows' ? 'Windows x64' : 'Android 12+'}</h3>
                <p>{platform === 'windows' ? 'Calendário, tarefas e integração com Outlook clássico. Instalador autónomo para Windows 10/11 de 64 bits.' : 'Aplicação nativa de calendário e tarefas. Instale o APK deste servidor.'}</p>
                {app ? (
                  <>
                    <p>Versão {app.version} · {(app.bytes / (1024 * 1024)).toFixed(1)} MB</p>
                    {!app.signed && <p>Instalador de testes sem assinatura Authenticode. Verifique a soma SHA256 e a origem antes de instalar.</p>}
                    {platform === 'android' && <p>Aplicação de testes assinada com a chave deste projeto. As atualizações Android exigem a mesma chave.</p>}
                    <p><a className="btn-primary" href={'/downloads/' + app.filename} download={app.filename}>Descarregar {platform === 'windows' ? (app.filename.endsWith('.exe') ? 'instalador Windows' : 'ZIP') : 'APK Android'}</a></p>
                    <details><summary>Verificação SHA256</summary><code style={{ overflowWrap: 'anywhere' }}>{app.sha256}</code></details>
                  </>
                ) : <p>Indisponível nesta versão do servidor. Aguarda uma compilação validada.</p>}
              </section>
            )
          })}
          <p>A instalação ou atualização no dispositivo é efetuada pelo utilizador. Atualizar o Docker substitui os pacotes disponíveis, não as aplicações já instaladas.</p>
        </>
      )}
    </div>
  )
}
