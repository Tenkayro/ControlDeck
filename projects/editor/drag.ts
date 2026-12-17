import { send } from './bridge'
import type { PointerEvent } from 'react'

// Keep the actual button content under the pointer, even across the library's scroll boundary.
export function beginDrag(event: PointerEvent<HTMLButtonElement>, source: string | number) {
  if (!event.isPrimary || event.button !== 0) return
  const button = event.currentTarget
  const {clientX: x, clientY: y, pointerId} = event
  const rect = button.getBoundingClientRect()
  let ghost: HTMLButtonElement | undefined
  let target: HTMLElement | null = null
  button.setPointerCapture(pointerId)

  function move(e: globalThis.PointerEvent) {
    if (e.pointerId !== pointerId) return
    if (!ghost) {
      if (Math.hypot(e.clientX - x, e.clientY - y) < 5) return
      ghost = button.cloneNode(true) as HTMLButtonElement
      ghost.classList.add('drag-preview')
      ghost.inert = true
      ghost.removeAttribute('data-slot')
      ghost.style.width = rect.width + 'px'
      ghost.style.height = rect.height + 'px'
      button.closest('.app')!.append(ghost)
      button.classList.add('drag-source')
      button.addEventListener('click', suppress, true)
    }
    ghost.style.transform = 'translate3d(' + (rect.left + e.clientX - x) + 'px,' + (rect.top + e.clientY - y) + 'px,0)'
    const hit = document.elementFromPoint(e.clientX, e.clientY)?.closest<HTMLElement>('[data-slot]') ?? null
    if (target !== hit) {
      target?.classList.remove('over')
      target = hit
      if (target !== button) target?.classList.add('over')
    }
  }

  function suppress(e: MouseEvent) {
    e.preventDefault()
    e.stopPropagation()
  }
  function finish(e?: globalThis.PointerEvent) {
    if (e && e.pointerId !== pointerId) return
    const slot = target?.dataset.slot
    if (ghost && e?.type === 'pointerup' && slot !== undefined && Number(slot) !== source) {
      if (typeof source === 'string') send('assign', source, Number(slot))
      else send('move', undefined, Number(slot), source)
    }
    if (ghost && !ghost.closest('[data-reduced=true]') && !matchMedia('(prefers-reduced-motion: reduce)').matches) {
      const preview = ghost
      const end = (e?.type === 'pointerup' && target ? target : button).getBoundingClientRect()
      const start = preview.getBoundingClientRect()
      const dx = end.left - start.left + (end.width - start.width) / 2
      const dy = end.top - start.top + (end.height - start.height) / 2
      const easing = getComputedStyle(button).getPropertyValue('--spring-ease').trim()
      preview.animate([
        { translate: '0px 0px', opacity: 1 },
        { translate: dx + 'px ' + dy + 'px', opacity: 0 }
      ], {duration: 280, easing: easing || 'cubic-bezier(.34,1.56,.64,1)'}).onfinish = () => preview.remove()
    } else ghost?.remove()
    target?.classList.remove('over')
    button.classList.remove('drag-source')
    button.removeEventListener('pointermove', move)
    button.removeEventListener('pointerup', finish)
    button.removeEventListener('lostpointercapture', finish)
    window.removeEventListener('blur', cancel)
    window.removeEventListener('keydown', escape)
    if (button.hasPointerCapture(pointerId)) button.releasePointerCapture(pointerId)
    setTimeout(() => button.removeEventListener('click', suppress, true), 0)
  }
  function cancel() { finish() }
  function escape(e: KeyboardEvent) { if (e.key === 'Escape') cancel() }
  button.addEventListener('pointermove', move)
  button.addEventListener('pointerup', finish)
  button.addEventListener('lostpointercapture', finish)
  window.addEventListener('blur', cancel)
  window.addEventListener('keydown', escape)
}
