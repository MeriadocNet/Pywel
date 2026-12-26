// A wide or tall window may fit the whole first batch. In that case the
// browser cannot send a scroll event, even if thousands of items remain.
export function watchItemPages(viewport, more, append) {
  let pending = false
  const resize = new ResizeObserver(schedule)
  resize.observe(viewport)
  viewport.addEventListener('scroll',schedule,{passive:true})
  function schedule() {
    if (!viewport.isConnected) {
      resize.disconnect()
      return
    }
    if (pending || !more()) return
    pending = true
    requestAnimationFrame(() => {
      pending = false
      if (!viewport.isConnected || !more() || !viewport.clientHeight || !viewport.clientWidth) return
      if (viewport.scrollHeight - viewport.scrollTop - viewport.clientHeight > 400) return
      // At most one batch per frame. Each pass rechecks the current filter
      // and geometry so resizing or changing the query cannot append old rows.
      append()
      schedule()
    })
  }
  return schedule
}
