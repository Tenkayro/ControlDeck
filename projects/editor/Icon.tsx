import glyphs from '../android/app/src/main/assets/fluent-icons.json'

export function Icon({name}: {name: string | null}) {
  const code = glyphs[name as keyof typeof glyphs] ?? glyphs.Grid
  return <i aria-hidden="true">{String.fromCodePoint(code)}</i>
}
