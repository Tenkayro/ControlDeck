import { t, type Display, type PhonePreview } from './bridge'

export const sampleDisplay: Display = {
  width: 800, height: 310, portrait: false, position: 'AUTO', bars: true, artwork: true,
  light: false, accent: '#78E0C1', metrics: ['CPU','GPU','RAM','TEMPERATURE','MEMORY']
}

export function geometry(display: Display, cols: number, capacity: number) {
  const {width, height, metrics, portrait} = display
  const lines = Math.ceil(capacity / cols)
  const columns = portrait ? lines : cols
  const rows = portrait ? cols : lines
  const natural = height * columns / rows + 8
  const auto = width - natural >= 140 && height >= 26 * metrics.length ? 'RIGHT' : 'BOTTOM'
  const edge = metrics.length ? (display.position === 'AUTO' ? auto : display.position) : 'OFF'
  const side = edge === 'LEFT' || edge === 'RIGHT'
  const rail = Math.min(140, width * .38)
  const bands = Math.ceil(metrics.length / Math.max(2, Math.floor(width / 118)))
  const across = side ? 1 : Math.ceil(metrics.length / (bands || 1))
  const barHeight = Math.min(height * .5, Array.from({length:bands}, (_,row) => {
    const hasBar = display.bars && metrics.slice(row*across,(row+1)*across).some(m => ['CPU','GPU','RAM'].includes(m))
    return hasBar ? 27 : 21
  }).reduce<number>((sum,value) => sum + value, bands ? 1 : 0))
  const availableWidth = side ? Math.min(natural, width - rail) : width
  const availableHeight = side ? height : height - barHeight
  const gap = Math.min(7, availableWidth / columns / 10, availableHeight / rows / 10)
  const step = Math.min((availableWidth + gap) / columns, (availableHeight + gap) / rows)
  const gridWidth = step * columns - gap
  const gridHeight = step * rows - gap
  const x = (width - gridWidth + (side ? (edge === 'LEFT' ? rail : -rail) : 0)) / 2
  const y = (availableHeight - gridHeight) / 2 + (edge === 'TOP' ? barHeight : 0)
  return {
    columns, across, side,
    grid: {left:x+'em', top:y+'em', width:gridWidth+'em', gap:gap+'em', gridTemplateColumns:'repeat('+columns+',minmax(0,1fr))'},
    monitor: side ? {width:rail+'em', left:(edge === 'LEFT' ? x-rail : x+gridWidth)+'em', height:'100%',
      rowGap:Math.max(2,Math.min(16,height / metrics.length - 22))+'em'}
      : {width:'100%', maxHeight:'50%', [edge === 'TOP' ? 'top' : 'bottom']:0, rowGap:'5em'}
  }
}

function reading(metric: string, hw: PhonePreview['hardware']): [string,string,number?] {
  const missing = t('status.noMeasurement')
  const format = (n:number) => n.toLocaleString(undefined,{maximumFractionDigits:2})
  const unit = (key:string, n:number) => t(key).replace('{0}',format(n))
  switch (metric) {
    case 'TEMPERATURE': return [t('status.gpu'),hw.gpuCelsius == null ? missing : unit('status.celsius',hw.gpuCelsius)]
    case 'MEMORY': return [t('status.ram'), hw.usedGiB == null ? missing :
      hw.ramGiB == null ? unit('status.gib',hw.usedGiB) : unit('monitor.used',hw.usedGiB).replace('{1}',format(hw.ramGiB))]
    case 'DOWNLOAD': case 'UPLOAD': {
      const rate = hw[metric === 'DOWNLOAD' ? 'downloadBps' : 'uploadBps']
      return [t('monitor.'+metric.toLowerCase()),rate == null ? missing :
        rate >= 1e6 ? unit('monitor.rateMB',rate/1e6) : unit('monitor.rateKB',rate/1000)]
    }
    case 'UPTIME': return [t('monitor.uptime'),hw.uptimeMinutes == null ? missing :
      unit('monitor.hours',Math.floor(hw.uptimeMinutes/60)).replace('{1}',String(hw.uptimeMinutes%60))]
    default: {
      const value = hw[metric.toLowerCase()]
      return [t('status.'+metric.toLowerCase()), value == null ? missing : unit('status.percent',value),value ?? 0]
    }
  }
}

export function Monitor({display, layout, hardware}: {
  display: Display; layout: ReturnType<typeof geometry>; hardware: PhonePreview['hardware']
}) {
  if (!display.metrics.length) return null
  return <div className={'phone-meter'+(layout.side?' vertical':'')} style={layout.monitor}>
    {display.metrics.map((metric,i) => {
      const [label,value,percent] = reading(metric,hardware)
      const length = Math.min(layout.across, display.metrics.length - Math.floor(i/layout.across)*layout.across)
      return <div key={metric} style={{width:(100/length)+'%'}}>
        <div><span>{label}</span>{value}</div>
        {display.bars && percent != null && <div className="meter-track"><b style={{width:percent+'%'}}/></div>}
      </div>
    })}
  </div>
}
