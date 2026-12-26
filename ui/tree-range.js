import {t} from './i18n.js'

// Pointer capture, scroll assist and cancellation are shared by both trees.
export function bindTreeRange({canvas,scroll,el,select,attribute,canStart,canEnd=()=>true,apply}){
  let drag=null
  const holdTime=300,selector='[data-'+attribute+']'
  function cancel(){
    if(!drag)return
    const d=drag;drag=null
    clearTimeout(d.timer);cancelAnimationFrame(d.frame)
    d.events.abort()
    if(canvas.hasPointerCapture(d.id))canvas.releasePointerCapture(d.id)
    for(const button of canvas.querySelectorAll('.qt-in-range,.qt-holding'))button.classList.remove('qt-in-range','qt-holding')
    el('.qt-ink polyline')?.removeAttribute('points')
    const text=el('.qt-actions span')
    if(text)text.textContent=''
  }
  function showRange(){
    const {start,end}=drag,buttons=canvas.querySelectorAll(selector)
    const bounds=canvas.getBoundingClientRect(),points=[]
    buttons.forEach((button,i)=>{
      const inside=end!=null&&i>=Math.min(start,end)&&i<=Math.max(start,end)
      button.classList.toggle('qt-in-range',inside)
      if(!inside)return
      const dot=button.querySelector('.qt-dot').getBoundingClientRect()
      points.push((dot.left+dot.width/2-bounds.left)+','+(dot.top+dot.height/2-bounds.top))
    })
    if(end<start)points.reverse()
    if(end!=null)points.push((drag.x-bounds.left)+','+(drag.y-bounds.top))
    el('.qt-ink polyline').setAttribute('points',points.join(' '))
    el('.qt-actions span').textContent=end==null?t('移回同一分支的节点或松开取消','Return to this branch or release to cancel'):
      t('已选 '+(Math.abs(end-start)+1)+' 项 · 松开预览','Selected '+(Math.abs(end-start)+1)+' · Release to review')
  }
  function updateEnd(){
    const target=document.elementFromPoint(drag.x,drag.y)
    const button=target?.closest(selector)
    const index=button&&canvas.contains(button)?+button.dataset[attribute]:null
    drag.end=index!=null&&canEnd(drag.start,index)?index:null
    showRange()
  }
  function autoScroll(){
    if(!drag?.held)return
    if(!canvas.isConnected)return cancel()
    const rect=scroll.getBoundingClientRect()
    if(drag.x>=rect.left&&drag.x<=rect.right&&drag.y>=rect.top&&drag.y<=rect.bottom){
      const dy=Math.max(0,drag.y-rect.bottom+44)-Math.max(0,rect.top+44-drag.y)
      if(dy){const old=scroll.scrollTop;scroll.scrollTop+=Math.sign(dy)*Math.ceil(Math.abs(dy)/4)
        if(old!==scroll.scrollTop)updateEnd()}
    }
    drag.frame=requestAnimationFrame(autoScroll)
  }
  canvas.onpointerdown=e=>{
    const target=e.target.closest(selector)
    if(e.button!==0||!target||drag)return
    const start=+target.dataset[attribute]
    e.preventDefault()
    if(!canStart(start))return select(start)
    const events=new AbortController()
    const d=drag={id:e.pointerId,start,end:start,x:e.clientX,y:e.clientY,held:false,events}
    canvas.setPointerCapture(e.pointerId)
    target.classList.add('qt-holding')
    window.addEventListener('keydown',event=>{if(event.key==='Escape')cancel()},{signal:events.signal})
    window.addEventListener('blur',cancel,{signal:events.signal})
    d.timer=setTimeout(()=>{
      if(drag!==d||!canvas.isConnected)return cancel()
      d.held=true;target.classList.remove('qt-holding');updateEnd();autoScroll()
    },holdTime)
  }
  canvas.onpointermove=e=>{
    if(drag?.id!==e.pointerId)return
    drag.x=e.clientX;drag.y=e.clientY
    if(drag.held)updateEnd()
  }
  canvas.onpointerup=e=>{
    if(drag?.id!==e.pointerId)return
    drag.x=e.clientX;drag.y=e.clientY
    if(drag.held)updateEnd()
    const {start,end,held}=drag
    cancel()
    if(end==null)return
    select(end)
    if(held)return apply(start,end)
  }
  canvas.onlostpointercapture=canvas.onpointercancel=e=>{if(e.pointerId===drag?.id)cancel()}
  return {cancel,dragging:()=>!!drag}
}
