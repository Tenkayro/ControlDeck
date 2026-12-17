import { readFile, writeFile, mkdir } from 'node:fs/promises'
import convert from 'svg2vectordrawable'
import catalog from '../shared/icons.json' with {type:'json'}

const android = process.argv[2] === 'android'
const output = android ? 'projects/android/app/build/generated/deckIcons' : 'projects/editor/build'
await mkdir(output, {recursive:true})
if (android) await mkdir(output + '/drawable', {recursive:true})
const icons = {}
const refs = []
for (const [id, source] of Object.entries(catalog)) {
  const brand = source.startsWith('brand/')
  const pkg = brand ? 'simple-icons' : 'lucide-static'
  const name = source.split('/').at(-1)
  const svg = await readFile('node_modules/' + pkg + '/icons/' + name + '.svg', 'utf8')
  icons[id] = svg
  if (!android) continue
  // The converter inherits presentation attributes from groups, not the SVG root.
  const input = brand ? svg : svg.replace('fill=', '><g fill=').replace('</svg>', '</g></svg>').replaceAll('currentColor', '#000000')
  const xml = await convert(input, {fillBlack:brand, floatPrecision:4})
  if (!xml.includes(brand ? 'android:fillColor' : 'android:strokeColor')) throw Error('Invalid vector: ' + id)
  const resource = 'deck_' + id.toLowerCase()
  await writeFile(output + '/drawable/' + resource + '.xml', xml)
  refs.push('<item>@drawable/' + resource + '</item>')
  if (id === 'Grid') await writeFile(output + '/drawable/ic_deck.xml', xml.replaceAll('#FF000000','#FF78E0C1'))
}
if (android) {
  await mkdir(output + '/values', {recursive:true})
  const ids = Object.keys(icons).map(id => '<item>' + id + '</item>')
  await writeFile(output + '/values/deck_icons.xml', '<resources><string-array name="deck_ids" translatable="false">' +
    ids.join('') + '</string-array><array name="deck_drawables">' + refs.join('') + '</array></resources>')
} else {
  await writeFile(output + '/icons.json', JSON.stringify(icons))
}
