import { useState } from 'react'
import { send, t, type Choice, type Deck } from './bridge'
import icons from './build/icons.json'

const masks = new Map(Object.entries(icons).map(([id, svg]) =>
  [id, 'url("data:image/svg+xml,' + encodeURIComponent(svg) + '")']))

export function Icon({name, color}: {name: string | null; color?: string | null}) {
  return <i aria-hidden="true" style={{maskImage: masks.get(name ?? '') ?? masks.get('Grid'), color: color ?? undefined}}/>
}

export function IconPicker({deck, icons}: {deck: Deck; icons: Choice[]}) {
  const [query, search] = useState('')
  const tile = deck.tiles.find(k => k.selected)!
  const selected = icons.find(item => (item.id ?? '') === deck.icon)
  const matches = icons.filter(item => item.id && (item.name + ' ' + item.id).toLowerCase().includes(query.trim().toLowerCase()))
  return <div className="icon-field">
    <span>{t('deck.icon')}</span>
    <button popoverTarget="icons" aria-label={t('deck.icon')}>
      {tile.image ? <img src={'data:image/png;base64,' + tile.image} alt=""/> : <Icon name={tile.symbol} color={tile.iconColor}/>}
      <span>{selected?.name ?? t('deck.icon')}</span><Icon name="ChevronDown"/>
    </button>
    <div id="icons" popover="auto"
      onToggle={event => {
        if (event.currentTarget.matches(':popover-open')) event.currentTarget.querySelector('input')?.focus()
        else search('')
      }}>
      <input type="search" value={query} placeholder={t('deck.iconSearch')} aria-label={t('deck.iconSearch')}
        onChange={event => search(event.target.value)}/>
      <button aria-pressed={deck.icon === ''} onClick={() => send('icon','')}>{t('deck.iconAutomatic')}</button>
      <div className="symbols">
        {matches.map(item => <button key={item.id} title={item.name} aria-label={item.name}
          aria-pressed={item.id === deck.icon} onClick={() => send('icon',item.id)}>
          <Icon name={item.id}/>
        </button>)}
        {!matches.length && <p>{t('deck.noIcons')}</p>}
      </div>
      <div className="row">
        <label>{t('deck.iconSize')} · {deck.iconSize}%
          <input type="range" min="60" max="160" step="5" value={deck.iconSize}
            onChange={event => send('iconSize', event.target.valueAsNumber)}/>
        </label>
        <input type="color" disabled={!!tile.image} aria-label={t('deck.iconColor')} title={t('deck.iconColor')}
          value={deck.iconColor ?? '#ffffff'} onChange={event => send('iconColor',event.target.value)}/>
        <button disabled={!deck.iconColor} onClick={() => send('iconColor','')} title={t('deck.iconReset')}>
          <Icon name="ArrowClockwise"/>
        </button>
      </div>
    </div>
  </div>
}
