import { describe, expect, it } from 'vitest'
import { parseAppManifest } from './AppDownloads'

const windows = { platform: 'windows', version: '0.1.0-preview', filename: '24seven-windows-x64-abcdef123456.zip', bytes: 42, sha256: 'a'.repeat(64), signed: false }
const manifest = { schema: 1, version: '0.1.0-preview', commit: 'abcdef123456', apps: [windows] }
describe('bundled app downloads', () => {
  it('accepts a Windows package and absent Android package', () => expect(parseAppManifest(manifest).apps).toHaveLength(1))
  it('accepts a Windows installer and a signed Android APK', () => {
    const installer = { ...windows, filename: '24seven-windows-x64-abcdef123456.exe' }
    const android = { ...windows, platform: 'android', signed: true, filename: '24seven-android-abcdef123456.apk' }
    expect(parseAppManifest({ ...manifest, apps: [installer, android] }).apps).toHaveLength(2)
    expect(() => parseAppManifest({ ...manifest, apps: [{ ...android, filename: '24seven-android-x.exe' }] })).toThrow()
  })
  it('rejects external URLs or traversal', () => {
    for (const filename of ['https://example.test/a.zip', '../24seven-windows-x64-x.zip', '24seven-windows-x64-x.apk']) {
      expect(() => parseAppManifest({ ...manifest, apps: [{ ...windows, filename }] })).toThrow()
    }
  })
  it('rejects unsigned Android packages and duplicate platforms', () => {
    expect(() => parseAppManifest({ ...manifest, apps: [{ ...windows, platform: 'android', filename: '24seven-android-x.apk' }] })).toThrow()
    expect(() => parseAppManifest({ ...manifest, apps: [windows, windows] })).toThrow()
  })
})
