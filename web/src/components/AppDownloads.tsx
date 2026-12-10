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
        typeof p.filename !== 'string' || !/^24seven-(windows-x64|android)-[a-zA-Z0-9._-]+\.(zip|apk)$/.test(p.filename) ||
        (p.platform === 'windows' ? !p.filename.startsWith('24seven-windows-x64-') || !p.filename.endsWith('.zip') :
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
      <h2>Download apps</h2>
      <p>Install the applications included in this server image. When your administrator updates the Docker container, new downloads become available here.</p>
      {isPending && <p role="status">Checking available applications…</p>}
      {isError && <p role="alert">Could not load application downloads. <button className="link-button" onClick={() => void refetch()}>Try again</button></p>}
      {data && (
        <>
          <p>Server bundle: {data.version}{data.commit ? ' · ' + data.commit.slice(0, 12) : ''}</p>
          {(['windows', 'android'] as const).map(platform => {
            const app = data.apps.find(p => p.platform === platform)
            return (
              <section key={platform} className="settings-card" style={{ marginTop: 16 }}>
                <h3>{platform === 'windows' ? 'Windows x64' : 'Android 14+'}</h3>
                <p>{platform === 'windows' ? 'Calendar, tasks and classic Outlook integration. Self-contained ZIP; includes optional installation scripts.' : 'Native calendar and tasks application. Install the APK from this server.'}</p>
                {app ? (
                  <>
                    <p>Version {app.version} · {(app.bytes / (1024 * 1024)).toFixed(1)} MB</p>
                    {!app.signed && <p>Unsigned development preview. Verify the SHA256 checksum before installing.</p>}
                    {platform === 'android' && <p>Preview app signed by this server project's preview key. Android updates require the same signing key.</p>}
                    <p><a className="btn-primary" href={'/downloads/' + app.filename} download={app.filename}>Download {platform === 'windows' ? 'ZIP' : 'APK'}</a></p>
                    <details><summary>SHA256 checksum</summary><code style={{ overflowWrap: 'anywhere' }}>{app.sha256}</code></details>
                  </>
                ) : <p>Not included in this server build. Ask your administrator for a newer validated image.</p>}
              </section>
            )
          })}
          <p>Installing or updating a device app remains a user action. Updating Docker replaces the available packages, not the apps already installed on devices.</p>
        </>
      )}
    </div>
  )
}
