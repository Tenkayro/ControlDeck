import { useEffect, useState } from 'react'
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

const groups = [
  ['settings.general', 'Settings'], ['app.appearance', 'Palette'],
  ['settings.integrations', 'SpeakerSettings'], ['update.title', 'Download']
] as const

function Toggle({label, hint, value, change}: {
  label: string; hint?: string; value: boolean; change: (value: boolean) => void
}) {
  return <label className="option">
    <span>{t(label)}{hint && <small>{t(hint)}</small>}</span>
    <input role="switch" type="checkbox" checked={value} onChange={event => change(event.target.checked)}/>
  </label>
}

function values(prefs: Preferences) {
  const {light, accentHex, autostart, automaticObs, port, reduceMotion, alwaysShowScrollbars, checkUpdates} = prefs
  return {light, accentHex, autostart, automaticObs, port, reduceMotion, alwaysShowScrollbars, checkUpdates,
    password: '', clearPassword: false}
}

export function Settings({prefs, status, defaultAccent}: {
  prefs: Preferences; status: Status; defaultAccent: string
}) {
  const [group, select] = useState(0)
  const [saved, setSaved] = useState(() => values(prefs))
  const [draft, setDraft] = useState(saved)
  const [feedback, showFeedback] = useState(false)
  const change = (patch: Partial<typeof draft>) => {
    setDraft({...draft, ...patch})
    showFeedback(false)
  }
  useEffect(() => {
    if (!prefs.saveCount) return
    const next = values(prefs)
    setSaved(next)
    setDraft(next)
  }, [prefs.saveCount])
  const dirty = (Object.keys(saved) as (keyof typeof saved)[]).some(key => draft[key] !== saved[key])
  const accent = /^#[0-9a-f]{6}$/i.test(draft.accentHex) ? draft.accentHex : defaultAccent
  const discord = status.discord
  return <main className="preferences">
    <div className="pref-layout">
      <div className="pref-menu scroll">
        <h1>{t('app.settings')}</h1>
        {groups.map(([label, icon], index) =>
          <button key={label} aria-current={index === group} onClick={() => select(index)}>
            <Icon name={icon}/>{t(label)}
          </button>)}
      </div>
      <div className="scroll pref-body" key={group}>
        <h2>{t(groups[group][0])}</h2>
        {group === 0 && <>
          <section>
            <h3><Icon name="Power"/>{t('settings.startup')}</h3>
            <Toggle label="settings.autostart" value={draft.autostart} change={autostart => change({autostart})}/>
            <Toggle label="settings.checkUpdates" hint="settings.checkHint" value={draft.checkUpdates}
              change={checkUpdates => change({checkUpdates})}/>
          </section>
          <section>
            <h3><Icon name="Monitor"/>{t('nav.deck')}</h3>
            <Toggle label="settings.motion" hint="settings.motionHint" value={draft.reduceMotion}
              change={reduceMotion => change({reduceMotion})}/>
            <Toggle label="settings.scrollbars" hint="settings.scrollHint" value={draft.alwaysShowScrollbars}
              change={alwaysShowScrollbars => change({alwaysShowScrollbars})}/>
          </section>
        </>}
        {group === 1 && <>
          <section>
            <h3>{t('settings.theme')}</h3>
            <div className="theme-choices">
              {[false,true].map(light => <button key={String(light)} aria-pressed={draft.light === light}
                onClick={() => change({light})}>
                <span className={light ? 'sample day' : 'sample'} style={{color:accent}}>
                  <Icon name="Grid"/><i/><i/><i/>
                </span>
                {t(light ? 'app.light' : 'app.dark')}
                {draft.light === light && <Icon name="Checkmark"/>}
              </button>)}
            </div>
          </section>
          <section>
            <h3>{t('app.accent')}</h3>
            <div className="row swatches">
              {[defaultAccent,'#77AEFF','#A78BFA','#F494BD','#FF956C','#E7C458'].map(color =>
                <button key={color} style={{backgroundColor:color}} title={color} aria-label={color}
                  aria-pressed={color.toLowerCase() === accent.toLowerCase()} onClick={() => change({accentHex:color})}/>)}
            </div>
            <div className="row">
              <input aria-label={t('app.accent')} type="color" value={accent} onChange={e => change({accentHex:e.target.value})}/>
              <input aria-label={t('app.accentHex')} value={draft.accentHex} size={9} maxLength={7}
                onChange={e => change({accentHex:e.target.value})}/>
              <button onClick={() => change({accentHex:defaultAccent})}><Icon name="ArrowClockwise"/>{t('app.accentReset')}</button>
            </div>
          </section>
        </>}
        {group === 2 && <>
          <section>
            <h3><Icon name="Discord"/>{t('categories.discord')}</h3>
            <p role="status">{status.discordBusy ? t('discord.wait') : discord.account
              ? t('discord.connected').replace('{0}', discord.account) : discord.message ?? t('discord.details')}</p>
            <div className="row">
              {status.discordBusy ? <button onClick={() => send('discordCancel')}>{t('app.cancel')}</button> : <>
                {!discord.account && <button onClick={() => send('discordConnect')}>{t('discord.connect')}</button>}
                {discord.linked && <button onClick={() => send('discordDisconnect')}>{t('discord.disconnect')}</button>}
              </>}
            </div>
          </section>
          <section>
            <h3><Icon name="ObsStudio"/>{t('categories.obs')}</h3>
            <Toggle label="obs.automatic" value={draft.automaticObs}
              change={automaticObs => change({automaticObs, password:'', clearPassword:false})}/>
            {draft.automaticObs ? <>
              <p role="status">{prefs.obsMessage}</p>
              <button onClick={() => send('setup')}>{t('obs.setup')}</button>
            </> : <>
              <label>{t('settings.obsPort')}<input inputMode="numeric" maxLength={5} value={draft.port}
                onChange={e => change({port:e.target.value})}/></label>
              <label>{t('settings.obsPassword')}<input type="password" autoComplete="off" maxLength={256}
                value={draft.password} onChange={e => change({password:e.target.value})} disabled={draft.clearPassword}
                placeholder={prefs.hasPassword ? t('settings.keepPassword') : ''}/></label>
              {prefs.hasPassword && <Toggle label="settings.clearPassword" value={draft.clearPassword}
                change={clearPassword => change({clearPassword, password:''})}/>}
            </>}
          </section>
          <section><h3><Icon name="Spotify"/>{t('categories.spotify')}</h3><p>{t('settings.spotify')}</p></section>
        </>}
        {group === 3 && <section>
          <h3><Icon name="Download"/>{t('settings.version')} · {prefs.version}</h3>
          <Updates status={status}/>
          <button disabled={status.isBusy} onClick={() => send('check')}>{t('update.check')}</button>
        </section>}
      </div>
    </div>
    {(dirty || feedback) && <footer>
      <span role="status">{feedback ? prefs.message : t('settings.unsaved')}</span>
      {dirty && <>
        <button onClick={() => {setDraft(saved); showFeedback(false)}}>{t('settings.discard')}</button>
        <button className="primary" onClick={() => {send('save',draft); showFeedback(true)}}>
          <Icon name="Save"/>{t('app.save')}
        </button>
      </>}
    </footer>}
  </main>
}
