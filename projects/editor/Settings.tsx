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

type Setting = 'light' | 'reduceMotion' | 'alwaysShowScrollbars' | 'checkUpdates' | 'autostart' |
  'automaticObs' | 'accentHex' | 'port' | 'password' | 'clearPassword'

function change(field: Setting, value: string | boolean) {
  send('setting', {field, value})
}

function SettingInput({field, value, label, placeholder}: {
  field: 'accentHex' | 'port' | 'password'; value: string; label: string; placeholder?: string
}) {
  const [input, edit] = useState<string | null>(null)
  const secret = field === 'password'
  const invalid = input !== null && (field === 'accentHex' ? !/^#[0-9a-f]{6}$/i.test(input)
    : field === 'port' && (!/^\d+$/.test(input) || Number(input) < 1 || Number(input) > 65535))
  return <label className="setting-input">
    {field !== 'accentHex' && t(label)}
    <input type={secret ? 'password' : 'text'} autoComplete="off" aria-label={t(label)}
      inputMode={field === 'port' ? 'numeric' : 'text'} aria-invalid={invalid} value={input ?? value}
      maxLength={secret ? 256 : field === 'port' ? 5 : 7} size={field === 'accentHex' ? 9 : 20}
      placeholder={placeholder} onChange={event => edit(event.target.value)}
      onKeyDown={event => {
        if (event.key === 'Escape') edit(null)
        if (event.key === 'Enter' && !event.nativeEvent.isComposing) event.currentTarget.blur()
      }}
      onBlur={() => {
        if (invalid) return
        if (input !== null && input !== value && input.length) change(field, input)
        edit(null)
      }}/>
    {invalid && <small>{t(field === 'port' ? 'error.obsPort' : 'app.accentInvalid')}</small>}
  </label>
}

export function Settings({prefs, status, defaultAccent}: {
  prefs: Preferences; status: Status; defaultAccent: string
}) {
  const [group, select] = useState(0)
  const accent = prefs.accentHex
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
        <div className="pref-heading"><h2>{t(groups[group][0])}</h2>
          <small><Icon name="Checkmark"/>{t('settings.auto')}</small></div>
        {group === 0 && <>
          <section>
            <h3><Icon name="Power"/>{t('settings.startup')}</h3>
            <Toggle label="settings.autostart" value={prefs.autostart} change={autostart => change('autostart', autostart)}/>
            <Toggle label="settings.checkUpdates" hint="settings.checkHint" value={prefs.checkUpdates}
              change={checkUpdates => change('checkUpdates', checkUpdates)}/>
          </section>
          <section>
            <h3><Icon name="Monitor"/>{t('nav.deck')}</h3>
            <Toggle label="settings.motion" hint="settings.motionHint" value={prefs.reduceMotion}
              change={reduceMotion => change('reduceMotion', reduceMotion)}/>
            <Toggle label="settings.scrollbars" hint="settings.scrollHint" value={prefs.alwaysShowScrollbars}
              change={alwaysShowScrollbars => change('alwaysShowScrollbars', alwaysShowScrollbars)}/>
          </section>
        </>}
        {group === 1 && <>
          <section>
            <h3>{t('settings.theme')}</h3>
            <div className="theme-choices">
              {[false,true].map(light => <button key={String(light)} aria-pressed={prefs.light === light}
                onClick={() => change('light', light)}>
                <span className={light ? 'sample day' : 'sample'} style={{color:accent}}>
                  <Icon name="Grid"/><i/><i/><i/>
                </span>
                {t(light ? 'app.light' : 'app.dark')}
                {prefs.light === light && <Icon name="Checkmark"/>}
              </button>)}
            </div>
          </section>
          <section>
            <h3>{t('app.accent')}</h3>
            <div className="row swatches">
              {[defaultAccent,'#77AEFF','#A78BFA','#F494BD','#FF956C','#E7C458'].map(color =>
                <button key={color} style={{backgroundColor:color}} title={color} aria-label={color}
                  aria-pressed={color.toLowerCase() === accent.toLowerCase()} onClick={() => change('accentHex', color)}/>)}
            </div>
            <div className="row">
              <input aria-label={t('app.accent')} type="color" value={accent} onChange={e => change('accentHex', e.target.value)}/>
              <SettingInput key={accent} field="accentHex" value={accent} label="app.accentHex"/>
              <button onClick={() => change('accentHex', defaultAccent)}><Icon name="ArrowClockwise"/>{t('app.accentReset')}</button>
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
            <Toggle label="obs.automatic" value={prefs.automaticObs}
              change={automaticObs => change('automaticObs', automaticObs)}/>
            {prefs.automaticObs ? <>
              <p role="status">{prefs.obsMessage}</p>
              <button onClick={() => send('setup')}>{t('obs.setup')}</button>
            </> : <>
              <SettingInput field="port" value={prefs.port} label="settings.obsPort"/>
              <SettingInput field="password" value="" label="settings.obsPassword"
                placeholder={prefs.hasPassword ? t('settings.keepPassword') : ''}/>
              <p>{t('settings.passwordHint')}</p>
              {prefs.hasPassword && <button onClick={() => change('clearPassword',true)}>
                <Icon name="Trash2"/>{t('settings.clearPassword')}</button>}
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

  </main>
}
