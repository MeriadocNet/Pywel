// Measure rendered widths. Tab count and labels change with language and game mode.
export function tabSplit(widths, available, gap=0) {
  const n=widths.length
  if(n<2||available<=0)return n
  const total=widths.reduce((a,b)=>a+b,0)
  if(total+(n-1)*gap<=available)return n
  let left=0,best=Infinity,index=1
  for(let i=1;i<n;i++){
    left+=widths[i-1]
    const width=Math.max(left+(i-1)*gap,total-left+(n-i-1)*gap)
    if(width<best){index=i;best=width}
  }
  return index
}

let observer,refresh
export function layoutTabs(tabs){
  const buttons=Array.from(tabs.querySelectorAll('button'))
  if(!buttons.length||!window.getComputedStyle)return
  const lines=[document.createElement('div'),document.createElement('div')]
  for(const line of lines)line.className='tab-line'
  lines[0].append(...buttons)
  tabs.replaceChildren(...lines)
  let previous=-1
  refresh=()=>{
    const gap=parseFloat(window.getComputedStyle(lines[0]).columnGap)||0
    const widths=buttons.map(b=>b.getBoundingClientRect().width)
    const split=tabSplit(widths,tabs.clientWidth,gap)
    if(split===previous)return
    previous=split
    const focused=tabs.contains(document.activeElement)?document.activeElement:null
    const two=split<buttons.length
    tabs.closest('#top').classList.toggle('two-lines',two)
    lines[0].replaceChildren(...buttons.slice(0,split))
    lines[1].replaceChildren(...buttons.slice(split))
    lines[1].hidden=!two
    focused?.focus({preventScroll:true})
    tabs.querySelector('button.on')?.scrollIntoView?.({block:'nearest',inline:'nearest'})
  }
  if(!observer){
    const measure=()=>refresh()
    if(typeof ResizeObserver!=='undefined'){
      observer=new ResizeObserver(measure)
      observer.observe(tabs)
    }else observer=true
    window.addEventListener('resize',measure)
    document.fonts?.addEventListener?.('loadingdone',measure)
  }
  refresh()
}
