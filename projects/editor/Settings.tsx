import { useState } from 'react'
import { send, t, type Preferences, type Status } from './bridge'
import { Icon } from './Icon'

export function Updates({status}: {status: Status}) {
  const transfer = status.download
  const mb = (bytes: number) => (bytes / 1e6).toLocaleString(undefined, {maximumFractionDigits: 2})
  return <div className="row">
    <span role="status">{status.status}
      {transfer && <>
        <progress value={transfer.bytes} max={transfer.total}/>
        {t('update.transfer').replace('{0}', String(Math.floor(100 * transfer.bytes / transfer.total)))
          .replace('{1}',mb(transfer.bytes)).replace('{2}',mb(transfer.total)).replace('{3}',mb(transfer.bytesPerSecond))}
      </>}
    </span>
    {status.hasUpdate && <button className="primary" disabled={status.isBusy}
      onClick={() => send('install')}>{t('update.install')}</button>}
  </div>
}

export function Settings({prefs, status, defaultAccent}: {
  prefs: Preferences; status: Status; defaultAccent: string
}) {
  const [accent, setAccent] = useState(prefs.accentHex)
  const [automatic, setAutomatic] = useState(prefs.automaticObs)
  const [password, setPassword] = useState('')
  const [clear, setClear] = useState(false)
  return <main className="scroll">
    <div className="page">
      <h1>{t('app.settings')}</h1>
      <section>
        <h2>{t('categories.discord')}</h2>
        <p role="status">{status.discordBusy ? t('discord.wait') : status.discord.account
          ? t('discord.connected').replace('{0}', status.discord.account)
          : status.discord.message ?? t('discord.details')}</p>
        <div className="row">
          {status.discordBusy ? <button onClick={() => send('discordCancel')}>{t('app.cancel')}</button> :
            <>
              {!status.discord.account && <button onClick={() => send('discordConnect')}>
                <Icon name="Chat"/>{t('discord.connect')}</button>}
              {status.discord.linked && <button onClick={() => send('discordDisconnect')}>{t('discord.disconnect')}</button>}
            </>}
        </div>
      </section>
      <form onSubmit={event => {
        event.preventDefault()
        const data = new FormData(event.currentTarget)
        send('save', {light: data.has('light'), autostart: data.has('autostart'),
          accentHex: accent, automaticObs: automatic, port: data.get('port') ?? prefs.port,
          password: automatic ? '' : password, clearPassword: !automatic && clear})
        setPassword('')
        setClear(false)
      }}>
        <section>
          <h2>{t('app.appearance')}</h2>
          <label className="check"><input name="light" type="checkbox" defaultChecked={prefs.light}/>{t('app.light')}</label>
          <div className="row">
            <label htmlFor="accent">{t('app.accent')}</label>
            <input id="accent" type="color" value={/^#[0-9a-f]{6}$/i.test(accent) ? accent : defaultAccent}
              onChange={e => setAccent(e.target.value)}/>
            <input aria-label={t('app.accentHex')} value={accent} maxLength={7} size={8}
              onChange={e => setAccent(e.target.value)}/>
            <button type="button" title={t('app.accentReset')} onClick={() => setAccent(defaultAccent)}>
              <Icon name="ArrowClockwise"/>
            </button>
          </div>
          <label className="check"><input name="autostart" type="checkbox" defaultChecked={prefs.autostart}/>
            {t('settings.autostart')}</label>
        </section>
        <section>
          <h2>{t('categories.obs')}</h2>
          <label className="check"><input type="checkbox" checked={automatic}
            onChange={e => setAutomatic(e.target.checked)}/>{t('obs.automatic')}</label>
          <div hidden={!automatic}>
            <p role="status">{prefs.obsMessage}</p>
            <button type="button" onClick={() => send('setup')}>{t('obs.setup')}</button>
          </div>
          <div hidden={automatic}>
            <div className="row bottom">
              <label>{t('settings.obsPort')}<input name="port" maxLength={5} defaultValue={prefs.port}/></label>
              <label>{t('settings.obsPassword')}<input type="password" autoComplete="off" maxLength={256}
                value={password} onChange={e => setPassword(e.target.value)} disabled={clear}
                placeholder={prefs.hasPassword ? t('settings.keepPassword') : ''}/></label>
            </div>
            {prefs.hasPassword && <label className="check"><input type="checkbox" checked={clear}
              onChange={e => { setClear(e.target.checked); setPassword('') }}/>{t('settings.clearPassword')}</label>}
          </div>
        </section>
        <div className="row">
          <button type="submit" className="primary"><Icon name="Save"/>{t('app.save')}</button>
          <span role="status">{prefs.message}</span>
        </div>
      </form>
      <section>
        <h2>{t('update.title')}</h2>
        <Updates status={status}/>
        <button disabled={status.isBusy} onClick={() => send('check')}>{t('update.check')}</button>
      </section>
    </div>
  </main>
}
