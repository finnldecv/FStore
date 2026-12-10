// Generates the demo product placeholder images into public/images/products/<slug>.svg.
// Run by hand (node scripts/generate-product-images.mjs); the output is committed, so the build needs nothing extra.
// The colours are literals on purpose: an <img> SVG cannot read the CSS design tokens.
import { mkdirSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'

const outDir = join(dirname(fileURLToPath(import.meta.url)), '..', 'public', 'images', 'products')

const palettes = {
  footwear: ['#FFE7B0', '#F59E0B'],
  apparel: ['#FFD3CC', '#F0614F'],
  accessories: ['#FFE0C2', '#E8873A'],
  equipment: ['#FBD5C0', '#D9485B'],
}
const ink = '#2A2623'
const paper = '#FFFFFF'
const soft = 'rgba(255,255,255,0.55)'

// Each shape is drawn in an 800x600 box around its centre (400, 300).
const shapes = {
  'trail-runner': `<path d="M170 380 C170 330 210 300 260 300 L330 290 L420 250 C470 240 520 280 560 320 L630 340 C650 345 655 380 630 390 L190 400 Z" fill="${ink}"/><path d="M180 400 H640 V425 H180 Z" fill="${paper}"/><path d="M360 300 L400 330 M390 285 L430 315" stroke="${paper}" stroke-width="10" stroke-linecap="round"/>`,
  'court-classic': `<path d="M180 390 C180 340 215 305 265 305 L335 300 L430 265 C480 260 520 300 555 335 L625 350 C645 355 650 390 625 395 L195 405 Z" fill="${paper}" stroke="${ink}" stroke-width="10"/><path d="M190 405 H630 V425 H190 Z" fill="${ink}"/><path d="M400 300 L470 330" stroke="${ink}" stroke-width="12" stroke-linecap="round"/>`,
  'everyday-slip-on': `<path d="M190 395 C190 350 230 320 280 322 L360 330 C420 300 500 300 560 335 L630 355 C650 360 650 395 625 400 L205 408 Z" fill="${ink}"/><path d="M360 330 C400 345 460 345 500 325" stroke="${paper}" stroke-width="12" fill="none" stroke-linecap="round"/><path d="M195 408 H630 V428 H195 Z" fill="${paper}"/>`,
  'winter-boot': `<path d="M300 150 H430 V300 L560 330 C600 340 640 360 640 395 L640 420 H260 L275 150 Z" fill="${ink}"/><path d="M290 150 H440 V190 H290 Z" fill="${paper}"/><path d="M260 420 H640 V445 H260 Z" fill="${paper}"/><path d="M330 230 H420 M330 265 H420" stroke="${soft}" stroke-width="10" stroke-linecap="round"/>`,
  'studio-sandal': `<path d="M200 400 C200 340 260 300 360 300 C470 300 560 330 610 380 C630 400 620 430 590 430 L240 430 C215 430 200 420 200 400 Z" fill="${ink}"/><path d="M300 330 L380 410 M400 320 L470 410" stroke="${paper}" stroke-width="20" stroke-linecap="round"/>`,
  'merino-base-layer': `<path d="M290 150 L360 180 C380 200 420 200 440 180 L510 150 L640 240 L590 310 L540 280 V450 H260 V280 L210 310 L160 240 Z" fill="${ink}"/><path d="M360 180 C380 215 420 215 440 180" stroke="${paper}" stroke-width="10" fill="none"/>`,
  'rain-shell-jacket': `<path d="M290 160 L360 140 C385 175 415 175 440 140 L510 160 L650 250 L600 340 L545 310 V470 H255 V310 L200 340 L150 250 Z" fill="${ink}"/><path d="M400 175 V470" stroke="${paper}" stroke-width="10"/><path d="M360 140 C375 100 425 100 440 140" stroke="${paper}" stroke-width="10" fill="none"/>`,
  'training-tee': `<path d="M300 160 C340 195 460 195 500 160 L620 220 L570 300 L520 275 V450 H280 V275 L230 300 L180 220 Z" fill="${ink}"/><path d="M300 160 C340 215 460 215 500 160" stroke="${paper}" stroke-width="10" fill="none"/>`,
  'fleece-hoodie': `<path d="M290 160 C320 110 480 110 510 160 L640 250 L590 345 L540 315 V470 H260 V315 L210 345 L160 250 Z" fill="${ink}"/><path d="M330 175 C360 235 440 235 470 175" stroke="${paper}" stroke-width="10" fill="none"/><path d="M310 380 H490 L470 440 H330 Z" fill="${soft}"/>`,
  'tapered-joggers': `<path d="M290 130 H510 L540 260 L520 470 H440 L400 270 L360 470 H280 L260 260 Z" fill="${ink}"/><path d="M290 130 H510 V165 H290 Z" fill="${paper}"/><path d="M400 165 V270" stroke="${paper}" stroke-width="8"/>`,
  'canvas-backpack': `<path d="M290 200 C290 140 510 140 510 200 V450 C510 470 495 480 475 480 H325 C305 480 290 470 290 450 Z" fill="${ink}"/><path d="M290 200 H510 V260 H290 Z" fill="${soft}"/><rect x="340" y="320" width="120" height="90" rx="14" fill="${paper}"/><path d="M360 345 H440" stroke="${ink}" stroke-width="10" stroke-linecap="round"/>`,
  'wool-beanie': `<path d="M230 360 C230 210 330 150 400 150 C470 150 570 210 570 360 Z" fill="${ink}"/><rect x="220" y="350" width="360" height="80" rx="20" fill="${paper}"/><circle cx="400" cy="140" r="30" fill="${paper}"/><path d="M300 365 V420 M360 365 V420 M420 365 V420 M480 365 V420" stroke="${ink}" stroke-width="8" opacity="0.5"/>`,
  'sport-cap': `<path d="M250 340 C250 220 330 180 400 180 C470 180 550 220 550 340 Z" fill="${ink}"/><path d="M230 340 H560 C620 340 670 370 680 395 C600 380 480 380 230 375 Z" fill="${paper}"/><circle cx="400" cy="175" r="14" fill="${paper}"/>`,
  'crew-socks-3-pack': `<path d="M210 160 H290 V330 L350 400 C370 430 340 470 300 465 L230 450 C190 440 180 400 200 370 Z" fill="${ink}"/><path d="M360 160 H440 V330 L500 400 C520 430 490 470 450 465 L380 450 C340 440 330 400 350 370 Z" fill="${paper}" stroke="${ink}" stroke-width="8"/><path d="M510 160 H590 V330 L650 400 C670 430 640 470 600 465 L530 450 C490 440 480 400 500 370 Z" fill="${ink}"/><path d="M210 190 H290 M510 190 H590" stroke="${paper}" stroke-width="12"/>`,
  'leather-belt': `<path d="M120 260 H680 V340 H120 Z" fill="${ink}"/><rect x="330" y="225" width="140" height="150" rx="20" fill="none" stroke="${paper}" stroke-width="18"/><path d="M400 235 V300" stroke="${paper}" stroke-width="14" stroke-linecap="round"/><g fill="${soft}"><circle cx="560" cy="300" r="9"/><circle cx="600" cy="300" r="9"/><circle cx="640" cy="300" r="9"/></g>`,
  'yoga-mat': `<rect x="200" y="200" width="400" height="220" rx="16" fill="${ink}" transform="rotate(-8 400 310)"/><circle cx="580" cy="400" r="70" fill="${paper}" stroke="${ink}" stroke-width="16"/><circle cx="580" cy="400" r="30" fill="${ink}"/>`,
  'resistance-bands-set': `<g fill="none" stroke-width="22" stroke-linecap="round"><path d="M200 250 C300 130 500 130 600 250" stroke="${ink}"/><path d="M220 320 C310 220 490 220 580 320" stroke="${paper}"/><path d="M240 390 C320 310 480 310 560 390" stroke="${ink}"/></g><circle cx="200" cy="250" r="22" fill="${paper}"/><circle cx="600" cy="250" r="22" fill="${paper}"/>`,
  'insulated-bottle': `<rect x="350" y="120" width="100" height="70" rx="14" fill="${paper}"/><path d="M335 190 H465 V450 C465 480 445 495 420 495 H380 C355 495 335 480 335 450 Z" fill="${ink}"/><path d="M335 260 H465" stroke="${paper}" stroke-width="10"/><path d="M365 300 V440" stroke="${soft}" stroke-width="12" stroke-linecap="round"/>`,
  'pro-squat-rack': `<g fill="${ink}"><rect x="220" y="110" width="40" height="380"/><rect x="540" y="110" width="40" height="380"/><rect x="180" y="470" width="120" height="30"/><rect x="500" y="470" width="120" height="30"/><rect x="220" y="110" width="360" height="36"/></g><rect x="150" y="270" width="500" height="20" rx="8" fill="${paper}" stroke="${ink}" stroke-width="6"/><rect x="170" y="235" width="36" height="90" rx="8" fill="${ink}"/><rect x="594" y="235" width="36" height="90" rx="8" fill="${ink}"/>`,
}

const categories = {
  footwear: ['trail-runner', 'court-classic', 'everyday-slip-on', 'winter-boot', 'studio-sandal'],
  apparel: ['merino-base-layer', 'rain-shell-jacket', 'training-tee', 'fleece-hoodie', 'tapered-joggers'],
  accessories: ['canvas-backpack', 'wool-beanie', 'sport-cap', 'crew-socks-3-pack', 'leather-belt'],
  equipment: ['yoga-mat', 'resistance-bands-set', 'insulated-bottle', 'pro-squat-rack'], // no foam-roller: it has no image on purpose
}

mkdirSync(outDir, { recursive: true })
let count = 0
for (const [category, slugs] of Object.entries(categories)) {
  const [from, to] = palettes[category]
  for (const slug of slugs) {
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 800 600" width="800" height="600" role="img" aria-label="${slug.replaceAll('-', ' ')}">
<defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="${from}"/><stop offset="1" stop-color="${to}"/></linearGradient></defs>
<rect width="800" height="600" fill="url(#g)"/>
<ellipse cx="400" cy="500" rx="240" ry="22" fill="rgba(0,0,0,0.12)"/>
${shapes[slug]}
</svg>
`
    writeFileSync(join(outDir, `${slug}.svg`), svg)
    count++
  }
}
console.log(`Wrote ${count} images to ${outDir}`)
