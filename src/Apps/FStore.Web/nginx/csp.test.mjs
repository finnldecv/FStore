// Renders the CSP template the way the container does: 15-image-origins.envsh sets IMG_SRC_EXTRA, envsubst fills the template.
import { spawnSync } from 'node:child_process'
import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { describe, expect, it } from 'vitest'

const dir = dirname(fileURLToPath(import.meta.url))
const template = readFileSync(join(dir, 'snippets', 'security-headers.conf.template'), 'utf8')
const hasSh = spawnSync('sh', ['-c', 'true']).status === 0

function run(imageOrigins) {
  const env = { ...process.env }
  delete env.IMAGE_ORIGINS
  if (imageOrigins !== undefined) env.IMAGE_ORIGINS = imageOrigins
  const r = spawnSync('sh', ['-c', '. "$1" && printf %s "$IMG_SRC_EXTRA"', 'sh', join(dir, '15-image-origins.envsh')], {
    env,
    encoding: 'utf8',
  })
  return { status: r.status, extra: r.stdout, stderr: r.stderr }
}

function imgSrc(imageOrigins) {
  const r = run(imageOrigins)
  expect(r.status).toBe(0)
  const csp = template
    .replace('${IMG_SRC_EXTRA}', r.extra)
    .replace('${API_ORIGIN}', 'http://localhost:5000')
    .split('\n')
    .find((l) => l.includes('Content-Security-Policy'))
  return /img-src ([^;]*);/.exec(csp)[1]
}

describe.skipIf(!hasSh)('CSP img-src', () => {
  it('keeps https: when IMAGE_ORIGINS is unset or empty', () => {
    expect(imgSrc(undefined)).toBe("'self' data: https:")
    expect(imgSrc('')).toBe("'self' data: https:")
    expect(imgSrc('  ')).toBe("'self' data: https:")
  })

  it('lists the configured origins instead of https:', () => {
    expect(imgSrc('https://images.example.com')).toBe("'self' data: https://images.example.com")
  })

  it('accepts spaces and commas and keeps ports', () => {
    expect(imgSrc('https://a.test, http://localhost:5173 https://b.test')).toBe(
      "'self' data: https://a.test http://localhost:5173 https://b.test",
    )
  })

  it.each(['images.example.com', 'ftp://a.test', "https://a.test'; script-src *", 'https://a.test/path'])(
    'refuses %s',
    (bad) => {
      expect(run(bad).status).not.toBe(0)
    },
  )
})
