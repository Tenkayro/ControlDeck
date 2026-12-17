import { useRef, useState } from 'react'
import { beginDrag } from './drag'
import { edit, send, t, type Action, type Choice, type Deck } from './bridge'
import { Icon } from './Icon'

function Collection({kind, items, selected, removable}: {
  kind: 'Profile' | 'Page'; items: Choice[]; selected: string; removable: boolean
}) {
  const field = kind.toLowerCase()
  const menu = field + '-menu'
  return <div className="collection">
    <label>{t('deck.' + field)}
      <select value={selected} onChange={e => send(field, e.target.value)}>
        {items.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
      </select>
    </label>
    <button popoverTarget={menu} title={t('deck.' + field + 's')} style={{anchorName: '--' + menu}}>•••</button>
    <div popover="auto" id={menu} style={{positionAnchor: '--' + menu}}>
      {['create','rename','delete'].map(op =>
        <button key={op} disabled={op === 'delete' && !removable} popoverTarget={menu} popoverTargetAction="hide"
          onClick={() => send(op + kind)}>{t('deck.' + (op === 'delete' ? 'remove' : op))}</button>)}
    </div>
  </div>
}

const categories: Record<string,string> = {
  navigation: 'FolderOpen', obs: 'Video', audio: 'Speaker2', discord: 'Chat', system: 'Window'
}

function Library({actions, index}: {actions: Action[]; index: number}) {
  const [query, search] = useState('')
  const filter = query.trim().toLocaleLowerCase()
  const groups = new Map<string, Action[]>()
  for (const action of actions) {
    const category = action.category
    if (!(action.name + ' ' + t('categories.' + category)).toLocaleLowerCase().includes(filter)) continue
    if (!groups.has(category)) groups.set(category, [])
    groups.get(category)!.push(action)
  }
  return <aside>
    <h2>{t('deck.actions')}</h2>
    <div className="search"><input type="search" value={query} onChange={e => search(e.target.value)}
      placeholder={t('deck.search')} aria-label={t('deck.search')} /></div>
    <div className="library">
      {!groups.size && <p>{t('deck.noActions')}</p>}
      {[...groups].map(([category, items]) =>
        <details key={category + Boolean(filter)} open={!!filter || category === 'obs'}>
          <summary><Icon name={categories[category]} />{t('categories.' + category)}<Icon name="ChevronDown" /></summary>
          {items.map(action => <button key={action.id} title={t('deck.assignHint')}
            onPointerDown={e => beginDrag(e, action.id)}
            onClick={() => send('assign', action.id, index)}>
            <Icon name={action.icon} />{action.name}
          </button>)}
        </details>)}
    </div>
  </aside>
}

function Preview({deck}: {deck: Deck}) {
  const menu = useRef<HTMLDivElement>(null)
  const [context, setContext] = useState(deck.tiles[0])
  function choose(command: string) {
    menu.current?.hidePopover()
    send(command, deck.pageId, context.index)
  }
  return <div className="preview">
    {deck.tiles.map(tile => <button key={tile.index} data-slot={tile.index} aria-pressed={tile.selected}
      className="tile" data-empty={!tile.hasContent}
      style={{backgroundColor: tile.background ?? undefined, color: tile.foreground ?? undefined}}
      aria-label={tile.name} title={tile.name + '\n' + t('editor.move')}
      onClick={() => send('select', undefined, tile.index)}
      onPointerDown={e => tile.hasContent && beginDrag(e, tile.index)}
      onContextMenu={e => {
        e.preventDefault()
        setContext(tile)
        const popup = menu.current!
        const rect = e.currentTarget.getBoundingClientRect()
        popup.showPopover()
        popup.style.left = Math.max(0, Math.min(e.clientX || rect.left, innerWidth - popup.offsetWidth - 5)) + 'px'
        popup.style.top = Math.max(0, Math.min(e.clientY || rect.top, innerHeight - popup.offsetHeight - 5)) + 'px'
        popup.querySelector('button')?.focus()
      }}
      onKeyDown={e => {
        if (!e.altKey) return
        const offsets: Record<string,number> = {ArrowUp:-5, ArrowDown:5, ArrowLeft:-1, ArrowRight:1}
        const delta = offsets[e.key]
        if (!delta) return
        e.preventDefault()
        const next = tile.index + delta
        if (Math.abs(delta) === 1 && Math.floor(next/5) !== Math.floor(tile.index/5)) return
        if (deck.tiles.some(item => item.index === next)) {
          send('move', undefined, next, tile.index)
          const target = e.currentTarget.parentElement?.children[next % 15] as HTMLButtonElement
          target?.focus()
        }
      }}>
      {tile.image ? <img alt="" src={'data:image/png;base64,' + tile.image} /> :
        tile.hasContent ? <Icon name={tile.symbol} /> : <span className="empty">+</span>}
      {tile.label && <span>{tile.label}</span>}
    </button>)}
    <div ref={menu} className="tile-menu" popover="auto">
      <button onClick={() => choose('select')}>{t('deck.edit')}</button>
      <button disabled={!context.canRun} onClick={() => choose('runTile')}><Icon name="Play"/>{t('deck.run')}</button>
      <button disabled={!context.hasContent || !deck.tiles.some(k => !k.hasContent)}
        onClick={() => choose('duplicateTile')}><Icon name="Collections"/>{t('deck.duplicate')}</button>
      <button disabled={!context.hasContent} onClick={() => choose('deleteTile')}>{t('app.delete')}</button>
    </div>
  </div>
}

function Inspector({d, icons}: {d: Deck; icons: Choice[]}) {
  const field = { value: d.argument, maxLength: 2048, placeholder: d.argumentHint,
    onChange: (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => edit('argument', e.target.value) }
  return <section className="inspector">
    <div className="row">
      <h2 key={d.index}>{d.keyTitle}</h2>
      <button disabled={!d.canClear && !d.canApply} onClick={() => send('clear')}>{t('deck.clear')}</button>
      <button className="primary" disabled={!d.canApply} onClick={() => send('apply')}><Icon name="Checkmark"/>{t('app.apply')}</button>
    </div>
    <div className="fields">
      <label>{t('deck.label')}<input maxLength={40} value={d.label} onChange={e => edit('label', e.target.value)}/></label>
      <label>{t('deck.icon')}
        <select value={d.icon} onChange={e => send('icon', e.target.value)}>
          {d.icon === 'custom' && <option value="custom" disabled>{t('deck.icon')}</option>}
          {icons.map(icon => <option key={icon.id ?? ''} value={icon.id ?? ''}>{icon.name}</option>)}
        </select>
      </label>
      <button title={t('deck.importIcon')} onClick={() => send('import')}><Icon name="FolderOpen" /></button>
      <input type="color" value={d.color} title={t('deck.color')} aria-label={t('deck.color')}
        onChange={e => edit('color', e.target.value)} />
    </div>
    {d.discordChannel && <button onClick={() => send('discordChannel')}>
      <Icon name="Chat"/>{t(d.argument ? 'discord.changeChannel' : 'discord.chooseChannel')}
    </button>}
    {d.hasObsOptions && <button onClick={() => send('obs')}>{t('obs.configure')}</button>}
    {d.hasNavigationTarget && <div className="row bottom">
      <label>{d.navigationTargetLabel}
        <select value={d.argument} onChange={e => send('target', e.target.value)}>
          <option value="" disabled>—</option>
          {d.navigationTargets.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
        </select>
      </label>
      {d.canOpenFolder && <button onClick={() => send('open')}>{t('nav.openFolder')}</button>}
    </div>}
    {d.hasArgument && <div className="row bottom">
      <label>{d.argumentHint}{d.multiline ? <textarea {...field} rows={3}/> : <input {...field}/>}</label>
      {d.canBrowseFile && <button onClick={() => send('file')}>{t('deck.selectFile')}</button>}
      {d.canBrowseFolder && <button onClick={() => send('folder')}>{t('deck.selectFolder')}</button>}
    </div>}
    {d.editStatus && <p role="alert">{d.editStatus}</p>}
  </section>
}

export function Workspace({deck: d, actions, icons}: {deck: Deck; actions: Action[]; icons: Choice[]}) {
  return <main className="workspace">
    <div className="canvas">
      <div className="sheet">
        <div className="row">
          <Collection kind="Profile" items={d.profiles} selected={d.profileId} removable={d.profiles.length > 1}/>
          <Collection kind="Page" items={d.pages} selected={d.pageId} removable={d.canDeletePage}/>
        </div>
        <Preview key={d.pageId + d.selectedScreen} deck={d}/>
        <div className="row controls">
          <button onClick={() => send('resize')}><Icon name="Grid"/>{d.tileCountLabel}</button>
          {d.screens.length > 1 && <label>{t('deck.screen')}
            <select value={d.selectedScreen} onChange={e => send('screen', Number(e.target.value))}>
              {d.screens.map(n => <option key={n} value={n-1}>{n}</option>)}
            </select>
          </label>}
        </div>
        <Inspector d={d} icons={icons}/>
      </div>
    </div>
    <Library actions={actions} index={d.index}/>
  </main>
}
