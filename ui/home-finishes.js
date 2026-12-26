import { $, dialog, esc, icon } from './app.js'
import { t } from './i18n.js'
import { changedTiles, paintTrail, yardGrid } from './home-layout.js'

const colors=['#bca384','#91aa87','#dab673','#b994a1','#809cac','#c7beb0','#9ac3b8','#b17769','#a38866','#887eb3']
const variants=(catalog,kind)=>Object.keys(catalog).filter(k=>catalog[k].kind===kind).map(Number)
const colorFor=(key,options)=>colors[options.indexOf(key)%colors.length]||'#697579'
export function pathArtwork(layout,catalog){
  if(!layout?.paths.length)return ''
  const options=variants(catalog,14)
  return `<g opacity=".7" pointer-events="none">${layout.paths.map(([x,z,key])=>
    `<rect x="${x/2}" y="${-(z+1)/2}" width=".484" height=".484" fill="${colorFor(key,options)}"/>`).join('')}</g>`
}

export async function editPaths(layout,catalog,name,objects,commit){
  const options=variants(catalog,14),label=t('铺设小径','Lay paths')
  const {halfW,halfH}=layout,cols=halfW*2,rows=halfH*2
  const initial=yardGrid(layout),undo=[],redo=[]
  let cells=initial.slice(),stroke
  const ask=dialog(label,`<div class="yard">
    <div class="yard-tools"><i></i><select data-path aria-label="${t('小径样式','Path style')}">
      ${options.map(key=>`<option value="${key}">${esc(name(key))} · ${key}</option>`).join('')}
      <option value="0">${t('橡皮擦','Eraser')}</option>
    </select><select data-width aria-label="${t('画笔宽度','Brush size')}">${[1,3,5].map(w=>`<option value="${w}">${w} × ${w}</option>`).join('')}</select>
    <button data-back title="${t('撤销','Undo')}">${icon('undo-2')}</button><button data-next title="${t('重做','Redo')}">${icon('redo-2')}</button></div>
    <div class="yard-frame"><canvas width="${cols*16}" height="${rows*16}" aria-label="${label}"></canvas></div>
    <small></small>
    <p>${t('左键拖动铺设，右键擦除。每格为 0.5 米，圆点表示已放置的物件。应用后整次修改记为一次操作。','Drag to paint and right-drag to erase. Cells measure 0.5 m. Dots mark placed objects. Apply to record all edits as one action.')}</p>
  </div>`,[['',t('取消','Cancel')],['ok',t('应用小径','Apply paths'),'primary']],'paintbrush')
  const canvas=$('.yard canvas'),ctx=canvas.getContext('2d'),path=$('.yard [data-path]'),width=$('.yard [data-width]')
  const back=$('.yard [data-back]'),next=$('.yard [data-next]'),ok=$('#modal [data-close=ok]')
  function draw(){
    ctx.fillStyle='#161e1e';ctx.fillRect(0,0,canvas.width,canvas.height)
    for(let i=0;i<cells.length;i++){
      ctx.fillStyle=cells[i]?colorFor(cells[i],options):'#263331'
      ctx.fillRect((i%cols)*16,(rows-1-Math.floor(i/cols))*16,15,15)
    }
    ctx.fillStyle='#cfc7ab52'
    ctx.fillRect(halfW*16-1,0,2,canvas.height)
    ctx.fillRect(0,halfH*16-1,canvas.width,2)
    for(const r of objects){
      ctx.beginPath()
      ctx.arc((r.x*2+halfW)*16,(halfH-r.z*2)*16,4.5,0,Math.PI*2)
      ctx.fillStyle='#ede5c9';ctx.strokeStyle='#2f3031';ctx.fill();ctx.stroke()
    }
    const n=changedTiles(initial,cells,layout).length
    $('.yard small').textContent=t(`${cols} × ${rows} 格 · 已更改 ${n} 格`,`${cols} × ${rows} grid · ${n} cells changed`)
    $('.yard-tools i').style.background=colorFor(+path.value,options)
    back.disabled=!!stroke||!undo.length
    next.disabled=!!stroke||!redo.length
    ok.disabled=!!stroke||!n
  }
  function at(e){
    const b=canvas.getBoundingClientRect()
    return {x:Math.floor(Math.min(1,Math.max(-.1,(e.clientX-b.left)/b.width))*cols)-halfW,
      z:halfH-1-Math.floor(Math.min(1,Math.max(-.1,(e.clientY-b.top)/b.height))*rows)}
  }
  function paint(e){
    const to=at(e)
    paintTrail(cells,layout,stroke.last,to,+width.value,stroke.key)
    stroke.last=to
    draw()
  }
  canvas.oncontextmenu=e=>e.preventDefault()
  canvas.onpointerdown=e=>{
    if(stroke||![0,2].includes(e.button))return
    e.preventDefault()
    stroke={id:e.pointerId,last:at(e),before:cells.slice(),key:e.button===2?0:+path.value}
    canvas.setPointerCapture(e.pointerId)
    paint(e)
  }
  canvas.onpointermove=e=>{if(stroke?.id===e.pointerId)paint(e)}
  canvas.onpointerup=e=>{
    if(stroke?.id!==e.pointerId)return
    paint(e)
    if(cells.some((v,i)=>v!==stroke.before[i])){
      undo.push(stroke.before)
      if(undo.length>128)undo.shift()
      redo.length=0
    }
    stroke=null
    draw()
  }
  canvas.onpointercancel=canvas.onlostpointercapture=e=>{
    if(stroke?.id===e.pointerId){cells=stroke.before;stroke=null;draw()}
  }
  back.onclick=()=>{redo.push(cells);cells=undo.pop();draw()}
  next.onclick=()=>{undo.push(cells);cells=redo.pop();draw()}
  path.onchange=draw
  draw()
  if(await ask!=='ok')return
  const tiles=changedTiles(initial,cells,layout)
  if(!stroke&&tiles.length)await commit('paths',{tiles},label+' × '+tiles.length)
}

export async function editSurfaces(layout,catalog,name,commit){
  const label=t('房间与墙面','Rooms & walls')
  const title=r=>[r.type==='room'?t('房间','Room'):name(r.key),'#'+(r.index+1),t('楼层 ','Floor ')+r.floor,`X ${+r.x.toFixed(1)} · Z ${+r.z.toFixed(1)}`].join(' · ')
  const options=variants(catalog,4)
  const ask=dialog(label,`<div class="hm-surface">
    <select id="surface-target" aria-label="${label}">${layout.surfaces.map((r,i)=>`<option value="${i}">${esc(title(r))}</option>`).join('')}</select>
    <div id="surface-inputs"></div><p>${t('仅改变现有房间或墙面的饰面。墙的两面按存档顺序排列。','Edit finishes on existing rooms or walls. Wall sides follow the order in the save.')}</p></div>`,
    [['',t('取消','Cancel')],['ok',t('应用饰面','Apply finishes'),'primary']],'house')
  const target=$('#surface-target'),inputs=$('#surface-inputs')
  const row=()=>layout.surfaces[+target.value]
  const select=(caption,id,original)=>`<label>${caption}<select id="${id}">${[...new Set([0,...options,original])].map(k=>
    `<option value="${k}" ${k===original?'selected':''}>${k?esc(name(k))+' · '+k:t('默认','Default')}</option>`).join('')}</select></label>`
  function load(){
    const r=row(),room=r.type==='room'
    inputs.innerHTML=select(room?t('地板','Floor'):t('墙面 A','Wall A'),'finish-a',r.first)+
      select(room?t('吊顶','Ceiling'):t('墙面 B','Wall B'),'finish-b',r.second)+
      (room?`<label><input id="has-ceiling" type="checkbox" ${r.ceiling?'checked':''}>${t('保留吊顶','Show ceiling')}</label>`:'')
    if(room){
      const enabled=$('#has-ceiling')
      enabled.onchange=()=>{$('#finish-b').disabled=!enabled.checked}
      enabled.onchange()
    }
  }
  target.onchange=load
  load()
  if(await ask!=='ok')return
  const r=row(),ceiling=$('#has-ceiling')?.checked??true
  await commit('surface',{index:r.index,type:r.type,objectId:r.objectId,ceiling,first:+$('#finish-a').value,
    second:ceiling?+$('#finish-b').value:r.second},label+' · '+title(r))
}
