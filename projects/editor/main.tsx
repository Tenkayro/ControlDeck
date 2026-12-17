import { useEffect } from 'react'
import { createRoot } from 'react-dom/client'
import { send, t, useEditor, type Pair } from './bridge'
import { Workspace } from './Deck'
import { Settings, Updates } from './Settings'
import { Icon } from './Icon'
import '@fontsource-variable/geist'
import './style.css'

function Devices({pair}: {pair: Pair}) {
  useEffect(() => {
    const timer = setInterval(() => send('tick'), 1000)
    return () => clearInterval(timer)
  }, [])
  return <main className="scroll">
    <div className="page">
      <h1>{t('devices.title')}</h1>
      <section className="pair">
        {pair.qr && <img alt={t('devices.showQr')} src={'data:image/png;base64,' + pair.qr}/>}
        <div>
          <h2>{t('devices.pairAndroid')}</h2>
          <label>{t('devices.networkAddress')}
            <select value={pair.address ?? ''} disabled={!pair.addresses.length} onChange={e => send('address', e.target.value)}>
              {pair.addresses.map(address => <option key={address}>{address}</option>)}
            </select>
          </label>
          <p>{pair.expiry}</p>
          <div className="row">
            <button onClick={() => send('offer')}>{t('devices.newCode')}</button>
            <button disabled={!pair.hasLink} onClick={() => send('copy')}>{t('devices.copy')}</button>
          </div>
          <p role="status">{pair.message}</p>
        </div>
      </section>
      <section>
        <h2>{t('devices.list')} ({pair.devices.length})</h2>
        {pair.devices.map(device => <div className="row" key={device.id}>
          <span>{device.name}</span><button onClick={() => send('revoke', device.id)}>{t('devices.revoke')}</button>
        </div>)}
      </section>
    </div>
  </main>
}

function App() {
  const {status, deck, prefs, pair, actions, icons, defaultAccent, error} = useEditor()
  if (!status) return null
  return <div className={'app' + (status.light ? ' light' : '')}
    style={{'--accent':status.accent, '--ink':status.ink} as React.CSSProperties}>
    <nav>
      <button aria-current={!!deck} onClick={() => !deck && send('tab','deck')}><Icon name="Grid"/>{t('nav.deck')}</button>
      <button aria-current={!!pair} disabled={!status.serverReady} onClick={() => !pair && send('tab','devices')}>
        <Icon name="QrCode"/>{t('devices.title')}</button>
      <button aria-current={!!prefs} onClick={() => !prefs && send('tab','settings')}>
        <Icon name="Settings"/>{t('app.settings')}</button>
      <span className={status.serverReady ? 'online' : ''}>{status.serverStatus}</span>
    </nav>
    {error && <div role="alert">{error}</div>}
    {deck && status.hasUpdate && <div className="notice"><Updates status={status}/></div>}
    {deck && <Workspace key={deck.profileId} status={status} deck={deck} actions={actions} icons={icons}/>}
    {pair && <Devices pair={pair}/>}
    {prefs && <Settings prefs={prefs} status={status} defaultAccent={defaultAccent}/>}
  </div>
}

createRoot(document.getElementById('root')!).render(<App/>)
send('ready')
