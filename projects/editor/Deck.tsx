import { geometry, Monitor, sampleDisplay } from './PhonePreview'
import { useEffect, useRef, useState } from 'react'
import { beginDrag } from './drag'
import { edit, send, t, type Action, type Choice, type Deck, type Status, type Song, type PhonePreview } from './bridge'
import { Icon, IconPicker } from './Icon'

function Collection({kind, items, selected, removable, folders = []}: {
  kind: 'Profile' | 'Page'; items: Choice[]; selected: string; removable: boolean; folders?: string[]
}) {
  const options = (folder: boolean) => items.filter(item => folders.includes(item.id) === folder)
    .map(item => <option key={item.id} value={item.id}>{item.name}</option>)
  const field = kind.toLowerCase()
  const menu = field + '-menu'
  return <div className="collection">
    <label>{t(folders.includes(selected) ? 'action.nav.folder.name' : 'deck.' + field)}
      <select value={selected} onChange={e => send(field, e.target.value)}>
        {folders.length ? <>
          <optgroup label={t('nav.pages')}>{options(false)}</optgroup>
          <optgroup label={t('nav.folders')}>{options(true)}</optgroup>
        </> : options(false)}
      </select>
    </label>
    {kind === 'Page' && <button title={t('deck.newPage')} aria-label={t('deck.newPage')} onClick={() => send('createPage')}>+</button>}
    <button popoverTarget={menu} title={t('deck.' + field + 's')} style={{anchorName: '--' + menu}}>•••</button>
    <div popover="auto" id={menu} style={{positionAnchor: '--' + menu}}>
      {['create','rename','delete'].filter(op => kind !== 'Page' || op !== 'create').map(op =>
        <button key={op} disabled={op === 'delete' && !removable} popoverTarget={menu} popoverTargetAction="hide"
          onClick={() => send(op + kind)}>{t('deck.' + (op === 'delete' ? 'remove' : op))}</button>)}
    </div>
  </div>
}

const categories: Record<string,string> = {
  navigation: 'FolderOpen', obs: 'ObsStudio', audio: 'Speaker2', spotify: 'Spotify', discord: 'Discord', system: 'Window'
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
    <p className="assign-help">{t('deck.assignHint')}</p>
    <div className="search"><Icon name="Search"/><input id="action-search" type="search" value={query} onChange={e => search(e.target.value)}
      placeholder={t('deck.search')} aria-label={t('deck.search')} /></div>
    <div className="library">
      {!groups.size && <p>{t('deck.noActions')}</p>}
      {[...groups].map(([category, items]) =>
        <details key={category + Boolean(filter)} open={!!filter}>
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

function LayoutPicker({deck}: {deck: Deck}) {
  const [total, setTotal] = useState(String(deck.tileCount))
  const [limit, setLimit] = useState(String(deck.tilesPerScreen))
  const [width, setWidth] = useState(deck.columns)
  useEffect(() => setTotal(String(deck.tileCount)), [deck.tileCount])
  useEffect(() => {
    setLimit(String(deck.tilesPerScreen))
    setWidth(deck.columns)
  }, [deck.tilesPerScreen, deck.columns])
  const capacity = Number(limit)
  const valid = Number.isInteger(capacity) && capacity >= 1 && capacity <= 60
  const columns = valid ? Math.min(capacity, Math.max(Math.ceil(capacity / 6), width)) : width
  const rows = Math.ceil(capacity / columns)
  function resize(nextLimit: number, nextWidth: number) {
    if (!Number.isInteger(nextLimit) || nextLimit < 1 || nextLimit > 60) return
    const cols = Math.max(Math.ceil(nextLimit / 6), Math.min(nextLimit, nextWidth))
    setWidth(cols)
    send('resize', {pageId:deck.pageId, capacity:nextLimit, columns:cols})
  }
  return <>
    <button popoverTarget="layout" title={t('deck.layout')} onClick={() => {
      setTotal(String(deck.tileCount)); setLimit(String(deck.tilesPerScreen)); setWidth(deck.columns)
    }}><Icon name="Grid"/>{deck.tileCountLabel}</button>
    <div popover="auto" id="layout">
      <form onSubmit={event => {
        event.preventDefault()
        if (document.activeElement instanceof HTMLInputElement) document.activeElement.blur()
      }}>
        <h2>{t('deck.layout')}</h2>
        <div className="row presets">
          {[[4,2],[5,3],[6,3],[8,4]].map(([x,y]) =>
            <button type="button" key={x} aria-pressed={x === columns && x*y === capacity}
              onClick={() => {setLimit(String(x*y)); resize(x*y, x)}}>{x} × {y}</button>)}
        </div>
        <label>{t('deck.tileCount')}<input type="number" min={1} max={deck.maxTiles} required
          value={total} onBlur={() => {
            const count = Number(total)
            if (Number.isInteger(count) && count >= 1 && count <= deck.maxTiles && count !== deck.tileCount)
              send('resize', {pageId:deck.pageId, total:count})
            setTotal(String(deck.tileCount))
          }} onChange={event => setTotal(event.target.value)}/></label>
        <label>{t('deck.perScreen')}<input type="number" min={1} max={60} required
          value={limit} onBlur={() => {
            if (Number(limit) !== deck.tilesPerScreen) resize(capacity, columns)
            if (!valid) setLimit(String(deck.tilesPerScreen))
          }} onChange={event => setLimit(event.target.value)}/></label>
        <label>{t('deck.columns')}<select value={columns} onChange={event => resize(capacity,Number(event.target.value))}>
          {Array.from({length:10},(_,i) => i+1).filter(n => n <= capacity && capacity <= n*6)
            .map(n => <option key={n}>{n}</option>)}
        </select></label>
        {valid && <div className="mini-grid" style={{gridTemplateColumns:'repeat('+columns+', 12px)'}}>
          {Array.from({length:capacity},(_,i) => <b key={i} data-used={i < Number(total)}/>)}
        </div>}
        <p>{valid && Number(total) > 0 && t('deck.layoutSummary').replace('{0}',String(columns))
          .replace('{1}',String(rows)).replace('{2}',String(Math.ceil(Number(total)/capacity)))}</p>
        <button type="button" popoverTarget="layout" popoverTargetAction="hide">{t('app.done')}</button>
      </form>
    </div>
  </>
}

function Preview({deck, song, preview}: {preview: PhonePreview; deck: Deck; song: Song | null}) {
  const menu = useRef<HTMLDivElement>(null)
  const [context, setContext] = useState(deck.tiles[0])
  function choose(command: string) {
    menu.current?.hidePopover()
    send(command, deck.pageId, context.index)
  }
  const [device, chooseDevice] = useState('')
  const [sample, setSample] = useState(sampleDisplay)
  const phone = preview.phones.find(p => p.id === device) ?? preview.phones[0]
  const display = phone?.display ?? sample
  const layout = geometry(display, deck.columns, deck.tilesPerScreen)
  const {columns} = layout
  const ratio = display.width / display.height
  return <>
    <div className="row phone-choice">
      <Icon name="Monitor"/>
      {phone ? preview.phones.length === 1 ? phone.name :
        <select value={phone.id} aria-label={t('deck.previewDevice')} onChange={event => chooseDevice(event.target.value)}>
          {preview.phones.map(p => <option key={p.id} value={p.id}>{p.name}</option>)}
        </select> : <>
        {t('deck.previewSample')}
        <select aria-label={t('monitor.position')} value={sample.position} onChange={event => setSample({...sample,position:event.target.value})}>
          {['AUTO','TOP','BOTTOM','LEFT','RIGHT','OFF'].map(edge =>
            <option key={edge} value={edge}>{t('monitor.'+edge.toLowerCase())}</option>)}
        </select>
        <button title={t('rotation.title')} onClick={() => setSample({...sample,portrait:!sample.portrait,
          width:sample.portrait?800:360, height:sample.portrait?310:660})}><Icon name="ArrowClockwise"/></button>
      </>}
    </div>
    <div className="phone-frame" style={{aspectRatio:ratio,width:'min(100%, '+(ratio*58)+'dvh)'}}>
    <div className="phone-content" data-light={display.light} style={{fontSize:(100/display.width)+'cqw','--meter':display.accent} as React.CSSProperties}>
    <Monitor layout={layout} display={display} hardware={preview.hardware}/>
    <div className="preview" style={layout.grid}>
    {deck.tiles.map(tile => <button key={tile.index} data-slot={tile.index} aria-pressed={tile.selected}
      className="tile" data-empty={!tile.hasContent}
      style={{backgroundColor: tile.background ?? undefined, color: tile.foreground ?? undefined, "--size":tile.iconSize / 100} as React.CSSProperties}
      aria-label={tile.name} title={tile.name + '\n' + t('editor.move')}
      onClick={() => send('select', undefined, tile.index)}
      onDoubleClick={() => deck.folderSlots.includes(tile.index) && send('open', deck.pageId, tile.index)}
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
        const offsets: Record<string,number> = {ArrowUp:-columns, ArrowDown:columns, ArrowLeft:-1, ArrowRight:1}
        const delta = offsets[e.key]
        if (!delta) return
        e.preventDefault()
        const next = tile.index + delta
        if (['ArrowLeft','ArrowRight'].includes(e.key) && Math.floor((tile.index % deck.tilesPerScreen + delta)/columns) !== Math.floor((tile.index % deck.tilesPerScreen)/columns)) return
        if (deck.tiles.some(item => item.index === next)) {
          send('move', undefined, next, tile.index)
          const target = e.currentTarget.parentElement?.children[next % deck.tilesPerScreen] as HTMLButtonElement
          target?.focus()
        }
      }}>
      {song && deck.songSlots.includes(tile.index) ? <>
        {display.artwork && song.cover && <img className="cover" alt="" src={'data:image/png;base64,' + song.cover}/>}
        <div className="song"><Icon name={deck.infoSlots.includes(tile.index) ? 'Spotify' : song.playing ? 'Pause' : 'Play'}/>
          <div><strong>{song.title}</strong><small>{song.artist}</small></div>
        </div>
      </> : <>
      {tile.image ? <img alt="" src={'data:image/png;base64,' + tile.image} /> :
        tile.hasContent ? <Icon name={tile.symbol} color={tile.iconColor}/> : <span className="empty">+</span>}
      {deck.folderSlots.includes(tile.index) && <small className="folder-mark" title={t('nav.openFolder')}><Icon name="FolderOpen"/></small>}
      {tile.label && <span>{tile.label}</span>}
      </>}
    </button>)}
    <div ref={menu} className="tile-menu" popover="auto">
      <button onClick={() => choose('select')}><Icon name="Pencil"/>{t('deck.edit')}</button>
      <button disabled={!context.canRun} onClick={() => choose('runTile')}><Icon name="Play"/>{t('deck.run')}</button>
      <button disabled={!context.hasContent || !deck.tiles.some(k => !k.hasContent)}
        onClick={() => choose('duplicateTile')}><Icon name="Copy"/>{t('deck.duplicate')}</button>
      <button disabled={!context.hasContent} onClick={() => choose('deleteTile')}><Icon name="Trash2"/>{t('app.delete')}</button>
    </div>
    </div>
    </div>
    </div>
  </>
}

function Inspector({d, icons, connected, open}: {d: Deck; icons: Choice[]; connected: boolean; open: () => void}) {
  const tile = d.tiles.find(item => item.selected)!
  const field = { value: d.argument, onBlur: () => send('commit'), maxLength: 2048, placeholder: d.argumentHint,
    onChange: (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => edit('argument', e.target.value) }
  return <section className="inspector">
    <div className="row">
      <h2 key={d.index}>{d.keyTitle}</h2>
      {!tile.hasContent && <button className="primary" onClick={() => document.getElementById('action-search')?.focus()}>
        <Icon name="Plus"/>{t('deck.chooseAction')}</button>}
      {tile.canRun && <button onClick={() => send('runTile',d.pageId,d.index)}><Icon name="Play"/>{t('deck.run')}</button>}
      {(d.canClear || d.canApply) && <button title={t('deck.clear')} aria-label={t('deck.clear')} onClick={() => send('clear')}>
        <Icon name="Trash2"/></button>}
    </div>
    {tile.hasContent && <div className="fields">
      <label>{t('deck.label')}<input maxLength={40} value={d.label} onChange={e => edit('label', e.target.value)}/></label>
      <IconPicker deck={d} icons={icons}/>
      <button aria-label={t('deck.importIcon')} title={t('deck.importIcon')} onClick={() => send('import')}><Icon name="FolderOpen" /></button>
      <input type="color" value={d.color} title={t('deck.color')} aria-label={t('deck.color')}
        onChange={e => edit('color', e.target.value)} />
    </div>}
    {d.discordChannel && connected && <button onClick={() => send('discordChannel')}>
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
      {d.canOpenFolder && <button onClick={open}>{t('nav.openFolder')}</button>}
    </div>}
    {d.hasArgument && <div className="row bottom">
      <label>{d.argumentHint}{d.multiline ? <textarea {...field} rows={3}/> : <input {...field}/>}</label>
      {d.canBrowseFile && <button onClick={() => send('file')}>{t('deck.selectFile')}</button>}
      {d.canBrowseFolder && <button onClick={() => send('folder')}>{t('deck.selectFolder')}</button>}
    </div>}
    {d.editStatus && <p role="alert">{d.editStatus}</p>}
  </section>
}

export function Workspace({deck: d, actions, icons, status, song, preview}: {preview: PhonePreview; song: Song | null; status: Status; deck: Deck; actions: Action[]; icons: Choice[]}) {
  const parent = d.pages.find(p => p.id === d.parentId)
  const busy = status.discordBusy
  const connected = !!status.discord.account
  return <main className="workspace">
    <div className="canvas">
      <div className="sheet">
        <div className="row">
          <Collection kind="Profile" items={d.profiles} selected={d.profileId} removable={d.profiles.length > 1}/>
          <Collection folders={d.folderIds} kind="Page" items={d.pages} selected={d.pageId} removable={d.canDeletePage}/>
        </div>
        {d.folderIds.includes(d.pageId) && parent && <div className="row path">
          <button title={t('nav.back')} onClick={() => send('page', parent.id)}>
            <Icon name="ArrowLeft"/>{parent.name}
          </button>
          <Icon name="FolderOpen"/><span>{d.pages.find(p => p.id === d.pageId)?.name}</span>
        </div>}
        {d.needsDiscord && !connected && <div className="row discord-prompt" role="status">
          <Icon name="Discord"/>
          <span>{busy ? t('discord.wait') : t('discord.required')}
            {!busy && status.discord.message && <p>{status.discord.message}</p>}
          </span>
          <button className={busy ? '' : 'primary'} onClick={() => send(busy ? 'discordCancel' : 'discordConnect')}>
            {t(busy ? 'app.cancel' : 'discord.connect')}
          </button>
        </div>}
        <Preview song={song} preview={preview} deck={d}/>
        <div className="row controls">
          <LayoutPicker key={d.pageId} deck={d}/>
          {d.screens.length > 1 && <label>{t('deck.screen')}
            <select value={d.selectedScreen} onChange={e => send('screen', Number(e.target.value))}>
              {d.screens.map(n => <option key={n} value={n-1}>{n}</option>)}
            </select>
          </label>}
        </div>
        <Inspector connected={connected} open={() => send('open', d.pageId, d.index)} d={d} icons={icons}/>
      </div>
    </div>
    <Library actions={actions} index={d.index}/>
  </main>
}
