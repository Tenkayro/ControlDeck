import './scrollbars'
import { Devices } from './Devices'
import { createRoot } from 'react-dom/client'
import { send, t, useEditor } from './bridge'
import { Workspace } from './Deck'
import { Settings, Updates } from './Settings'
import { Icon } from './Icon'
import '@fontsource-variable/geist'
import './style.css'


function App() {
  const {song, preview, status, deck, prefs, pair, actions, icons, defaultAccent, error} = useEditor()
  if (!status) return null
  const count = status.connectedCount
  const connection = !status.serverReady ? status.serverStatus
    : count === 0 ? t('devices.noneConnected')
    : count === 1 ? t('devices.oneConnected')
    : t('devices.manyConnected').replace('{0}', String(count))
  return <div className={'app' + (status.light ? ' light' : '')}
    data-reduced={status.reduceMotion} data-scrollbars={status.alwaysShowScrollbars}
    style={{'--accent':status.accent, '--ink':status.ink} as React.CSSProperties}>
    <nav>
      <button aria-current={!!deck} onClick={() => !deck && send('tab','deck')}><Icon name="Grid"/>{t('nav.deck')}</button>
      <button aria-current={!!pair} title={connection} data-connected={count > 0} disabled={!status.serverReady} onClick={() => !pair && send('tab','devices')}>
        <Icon name="QrCode"/>{t('devices.title')}</button>
      <button aria-current={!!prefs} onClick={() => !prefs && send('tab','settings')}>
        <Icon name="Settings"/>{t('app.settings')}</button>
      {!count && status.serverReady && deck ? <button style={{marginLeft:'auto'}} title={connection}
        onClick={() => send('tab','devices')}>{t('devices.connectPhone')}</button> :
      <span role="status" title={connection} className={count > 0 ? 'online' : ''}>{connection}</span>}
    </nav>
    {error && <div role="alert">{error}</div>}
    {deck && status.hasUpdate && <div className="notice"><Updates status={status}/></div>}
    {deck && preview && <Workspace preview={preview} song={song} key={deck.profileId} status={status} deck={deck} actions={actions} icons={icons}/>}
    {pair && <Devices pair={pair}/>}
    {prefs && <Settings prefs={prefs} status={status} defaultAccent={defaultAccent}/>}
  </div>
}

createRoot(document.getElementById('root')!).render(<App/>)
send('ready')
