import { useEffect } from 'react'
import { send, t, type Pair } from './bridge'
import { Icon } from './Icon'

const stamp = new Intl.DateTimeFormat(undefined, {dateStyle:'medium', timeStyle:'short'})
const clock = new Intl.DateTimeFormat(undefined, {timeStyle:'medium'})

export function Devices({pair}: {pair: Pair}) {
  useEffect(() => {
    const timer = setInterval(() => send('tick'), 1000)
    return () => clearInterval(timer)
  }, [])
  const online = pair.devices.filter(device => device.connected).length
  return <main className="scroll">
    <div className="page devices">
      <div className="row">
        <h1>{t('devices.title')}</h1>
        {pair.hasLink
          ? <button onClick={() => send('stopOffer')}>{t('devices.stop')}</button>
          : <button className="primary" onClick={() => send('offer')}><Icon name="QrCode"/>{t('devices.add')}</button>}
      </div>
      {!pair.hasLink && <p>{t(pair.devices.length ? 'devices.knownHint' : 'devices.closed')}</p>}
      {pair.hasLink && <section className="pair">
        {pair.qr && <img alt={t('devices.showQr')} src={'data:image/png;base64,' + pair.qr}/>}
        <div>
          <h2>{t('devices.pairAndroid')}</h2>
          <p>{t('devices.instructions')}</p>
          {pair.addresses.length > 1 && <label>{t('devices.networkAddress')}
            <select value={pair.address ?? ''} onChange={e => send('address', e.target.value)}>
              {pair.addresses.map(address => <option key={address}>{address}</option>)}
            </select>
          </label>}
          <div className="row">
            <Icon name="Clock"/>{pair.expiry}
            <button onClick={() => send('copy')}><Icon name="Link"/>{t('devices.copy')}</button>
          </div>
        </div>
      </section>}
      <p role="status">{pair.message}</p>
      <section>
        <div className="row">
          <h2>{t('devices.list')} ({pair.devices.length})</h2>
          {t('devices.count').replace('{0}', String(online))}
        </div>
        {!pair.devices.length && <p>{t('devices.empty')}</p>}
        {pair.devices.map(device => <div className="row device" key={device.id}>
          <div>
            <strong>{device.name}</strong>
            <p>{device.connected ? t('devices.since').replace('{0}',stamp.format(device.connected))
              : t('devices.added').replace('{0}',stamp.format(device.added))}</p>
            {device.lastPress && <p>{t('devices.lastPress').replace('{0}',clock.format(device.lastPress))}</p>}
          </div>
          <div className={device.connected ? 'connection active' : 'connection'}>
            {t(device.connected ? 'devices.online' : 'devices.offline')}
          </div>
          <button onClick={() => send('revoke', device.id)}>{t('devices.revoke')}</button>
        </div>)}
      </section>
    </div>
  </main>
}
