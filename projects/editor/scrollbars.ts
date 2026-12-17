// Scroll events do not bubble. Capture them once, including dynamically opened menus.
const timers = new WeakMap<HTMLElement, number>()
document.addEventListener('scroll', event => {
  const panel = event.target
  if (!(panel instanceof HTMLElement)) return
  panel.classList.add('scrolling')
  clearTimeout(timers.get(panel))
  timers.set(panel, window.setTimeout(() => {
    panel.classList.remove('scrolling')
    timers.delete(panel)
  }, 650))
}, {capture:true, passive:true})

let edge: HTMLElement | null = null
function hover(panel: HTMLElement | null) {
  if (panel === edge) return
  edge?.classList.remove('scroll-edge')
  edge = panel
  panel?.classList.add('scroll-edge')
}
document.addEventListener('pointermove', event => {
  if (event.pointerType !== 'mouse' || event.buttons || !(event.target instanceof Element)) return
  const panel = event.target.closest<HTMLElement>('.scroll,.canvas,.library,.symbols,#layout,textarea,.workspace')
  if (!panel) return hover(null)
  const rect = panel.getBoundingClientRect()
  const vertical = rect.right - event.clientX <= 12 && panel.scrollHeight > panel.clientHeight
  const horizontal = rect.bottom - event.clientY <= 12 && panel.scrollWidth > panel.clientWidth
  hover(vertical || horizontal ? panel : null)
}, {passive:true})
document.documentElement.addEventListener('pointerleave', () => hover(null))
window.addEventListener('blur', () => hover(null))
