import { $, esc, icon, api, change, dialog, confirmBox, state, toast } from './app.js'
import { WORLD,WEST,NORTH,blank,clamp,originalGrid,paint,stroke,maskRenderer,composite,previewCanvas,offsetX,offsetY } from './fog-grid.js'
import { loadMaskSvg } from './mask-svg.js'
import { t, locale } from './i18n.js'

const fmt=n=>n.toLocaleString(locale())
const angle=d=>d*Math.PI/180
const rotated=(x,y,r)=>({x:x*Math.cos(r)-y*Math.sin(r),y:x*Math.sin(r)+y*Math.cos(r)})
const coord=(v,base,scale)=>clamp((v-base)/scale,0,WORLD)
export async function packFog(bytes){
  const stream=new Blob([bytes]).stream().pipeThrough(new CompressionStream('deflate'))
  const data=new Uint8Array(await new Response(stream).arrayBuffer())
  let s=''
  for(let i=0;i<data.length;i+=16384)s+=String.fromCharCode(...data.subarray(i,i+16384))
  return btoa(s)
}
const btn=(id,image,title,text='')=>`<button id="${id}" class="ghost" title="${title}" aria-label="${title}">${icon(image,16)}${text}</button>`
function contents(actions,presets,blendNames){
  return `<div class="fs-head"><h2>${t('迷雾编辑','Fog Editor')}</h2>${btn('fs-exit','x',t('退出迷雾编辑','Exit fog editor'))}</div>
    <div class="fs-tabs">${[['brush','brush',t('画笔','Brush')],['mask','shapes',t('矢量蒙版','Vector masks')]].map(([id,s,text])=>`<button data-tool="${id}">${icon(s,16)}${text}</button>`).join('')}</div>
    <div class="fs-scroll">
      <div class="fs-label">${t('迷雾操作','Fog action')}</div>
      <div class="fs-actions">${actions.map(([id,label,s])=>`<button data-action="${id}" title="${label}${t('迷雾',' fog')}">${icon(s,15)}${label}</button>`).join('')}</div>
      <section id="fs-brush">
        <div class="fs-line"><label for="fs-range">${t('画笔半径','Brush radius')}</label><output id="fs-value"></output></div>
        <input id="fs-range" type="range" min="10" max="1000" step="10" value="100">
        <div class="fs-presets">${[20,50,100,250,500].map(v=>`<button data-radius="${v}">${v}</button>`).join('')}</div>
        <div class="fs-section"><label class="fs-check"><input type="checkbox" id="fs-nexus">${icon('waypoints',17)}${t('激活沿途传送点','Activate waypoints along strokes')}</label>
          <div class="fs-kinds"><label class="fs-check"><input type="checkbox" id="fs-traces" checked>${t('阿比斯痕迹','Abyss Nexuses')} <b></b></label>
            <label class="fs-check"><input type="checkbox" id="fs-stones">${t('阿比斯标石','Abyss Cressets')} <b></b></label></div>
          <p>${t('只影响勾选后的笔迹。痕迹激活传送知识，标石启用发现记录，保留挑战与奖励进度。','Applies only to new strokes. Nexuses unlock fast travel. Cressets are marked discovered, preserving challenge and reward progress.')}</p>
          <div class="fs-line fs-travel"><span id="fs-route"></span><button class="ghost" id="fs-forget">${t('清空列表','Clear list')}</button></div>
        </div>
        <div class="fs-section fs-help"><div class="fs-label">${t('画布操作','Map controls')}</div>
          <p><kbd>${t('左键','Left button')}</kbd> ${t('单击或拖动画笔','Click or drag to paint')}</p>
          <p><kbd>${t('空格','Space')}</kbd> ${t('拖动平移地图','Drag to pan')}</p>
          <p><kbd>${t('滚轮','Wheel')}</kbd> ${t('缩放地图','Zoom the map')}</p>
          <p><kbd>[</kbd> <kbd>]</kbd> ${t('调整画笔大小','Resize the brush')}</p>
        </div>
        <p id="fs-under" hidden>${t('当前笔迹位于蒙版下方。可先在矢量蒙版页合并图层，再继续绘制。','Strokes appear below the masks. Merge layers in Vector masks to paint on top of them.')}</p>
      </section>
      <section id="fs-mask" hidden>
        <input id="fs-files" hidden multiple type="file" accept=".svg,image/svg+xml">
        <button id="fs-import">${icon('upload',17)}${t('导入单色 SVG','Import monochrome SVG')}</button>
        <div class="fs-presets">${presets.map(([name,s],i)=>`<button data-shape="${i}">${icon(s,14)}${name}</button>`).join('')}</div>
        <div class="fs-section">
          <div class="fs-line"><span class="fs-label" id="fs-count">${t('蒙版图层','Mask layers')}</span><div class="fs-tools">
            ${btn('fs-down','arrow-down',t('下移图层','Move layer down'))+btn('fs-up','arrow-up',t('上移图层','Move layer up'))+btn('fs-copy','copy',t('复制图层','Duplicate layer'))+btn('fs-delete','trash-2',t('删除图层','Delete layer'))}
          </div></div>
          <div id="fs-list"></div>
          <div id="fs-empty"><p>${t('可多选 SVG 导入，或先添加一个形状。透明底、白底黑图与黑底白图均可使用。','Import one or more SVGs, or start with a shape. Use a transparent background, black on white, or white on black.')}</p></div>
        </div>
        <div id="fs-transform" hidden>
          <div class="fs-pair"><label>${t('图层组合','Layer blend')}<select id="fs-blend">${Object.entries(blendNames).map(([k,v])=>`<option value="${k}">${v}</option>`).join('')}</select></label>
            <label>${t('选取范围','Selection')}<select id="fs-channel"><option value="alpha">${t('不透明区域','Opaque areas')}</option><option value="dark">${t('深色区域','Dark areas')}</option><option value="light">${t('浅色区域','Light areas')}</option></select></label></div>
          <div class="fs-pair">${[['w',t('宽度（米）','Width (m)')],['h',t('高度（米）','Height (m)')]].map(([k,v])=>`<label>${v}<input type="number" id="fs-${k}" min="10" max="48000" step="any"></label>`).join('')}</div>
          <div class="fs-line"><label class="fs-check"><input type="checkbox" id="fs-lock" checked>${t('锁定比例','Lock ratio')}</label>
            <label>${t('旋转','Rotation')} <input type="number" id="fs-rotation" aria-label="${t('旋转角度','Rotation angle')}" step="1"> °</label></div>
          <p>${t('拖动图形移动，拖角缩放，拖上方圆点旋转。按住 Ctrl 滚轮缩放图形。自下而上组合图层。','Drag the shape to move it, a corner to resize it, or the top handle to rotate it. Ctrl + scroll also resizes the shape. Layers combine from bottom to top.')}</p>
          <div class="fs-pair"><button id="fs-center">${icon('crosshair',15)}${t('移到视野','Center in view')}</button><button id="fs-stamp" title="${t('固定当前蒙版效果，继续绘制或添加其他蒙版','Merge the current masks into the canvas to keep painting or add new masks')}">${icon('layers',15)}${t('合并到画布','Merge layers')}</button></div>
        </div>
      </section>
    </div>
    <div class="fs-bottom">
      <button class="ghost" id="fs-log">${icon('history',16)}${t('绘制记录','Edit history')} <span></span>${icon('chevron-right',15)}</button>
      <div class="fs-stats"><span>${t('删除','Cleared')} <b id="fs-removed">0</b></span><span>${t('添加','Added')} <b id="fs-added">0</b></span><span title="${t('即将激活的传送点数','Waypoints to activate')}">${icon('waypoints',15)} <b id="fs-activated">0</b></span></div>
      <div class="fs-line"><button id="fs-reset">${t('清空预览','Clear preview')}</button><button id="fs-apply" class="primary">${icon('check',17)}${t('应用修改','Apply changes')}</button></div>
    </div>`
}

export function openFogStudio({root,canvas,records,save,geometry,redraw,moveTo,onClose}){
  const actions=[['remove',t('删除','Remove'),'sun'],['add',t('添加','Add'),'cloud-fog'],['invert',t('反相','Invert'),'contrast']]
  const presets=[
    [t('圆形','Circle'),'circle','<circle cx="50" cy="50" r="50"/>'],
    [t('方形','Square'),'square','<rect width="100" height="100"/>'],
    [t('菱形','Diamond'),'diamond','<path d="M50 0 100 50 50 100 0 50Z"/>']
  ]
  const blendNames={union:t('并集','Union'),subtract:t('减去','Subtract'),intersect:t('交集','Intersect'),xor:t('排除重叠','Exclude overlap')}
  const verb=op=>actions.find(a=>a[0]===op)[1]+t('迷雾',' fog')
  const original=originalGrid(save.overlay,t), raster=maskRenderer(), renderPreview=previewCanvas()
  const points=records.filter(p=>(p.group===21||p.group===22)&&p.u>=0&&p.u<1&&p.v>=0&&p.v<1)
    .map(p=>({x:p.u*WORLD,y:p.v*WORLD,key:p.group===22?p.id:p.key,stone:p.group===22,done:p.done,id:p.id}))
  const chosen=p=>el(p.stone?'stones':'traces').checked
  const split=set=>({travel:[...set].filter(k=>typeof k==='number'),stones:[...set].filter(k=>typeof k==='string')})
  const panel=document.createElement('aside'),bar=document.createElement('div')
  panel.className='fog-panel'
  panel.innerHTML=contents(actions,presets,blendNames)
  bar.className='fs-bar'
  bar.innerHTML=btn('fs-undo','undo-2',t('撤销预览  Ctrl+Z','Undo preview  Ctrl+Z'))+btn('fs-redo','redo-2',t('重做预览  Ctrl+Y','Redo preview  Ctrl+Y'))+
    '<i></i>'+btn('fs-pan','hand',t('平移地图（或按住空格拖动）','Pan map (or hold Space and drag)'),t('平移','Pan'))+btn('fs-compare','eye',t('查看原图','Show original fog'),t('原图','Original'))+
    btn('fs-colour','contrast',t('切换修改区域着色','Toggle highlights for edited areas'),t('着色','Highlight'))
  root.prepend(panel)
  canvas.parentElement.append(bar)
  root.classList.add('fog-editing')
  const el=id=>$('#fs-'+id,root),on=(id,fn)=>el(id).onclick=fn
  const abort=new AbortController()
  const listen=(target,event,fn)=>target.addEventListener(event,fn,{capture:true,signal:abort.signal})
  const initial=()=>({bits:original.slice(),travel:new Set(),unknown:new Set(),layers:[],active:0,maskOp:'remove'})
  const past=[],future=[]
  let draft=initial(),tool='brush',op='remove',radius=100,id=0,stale=true,colours=true,compare=false
  let cursor=null,drag=null,space=false,pan=false,loading=false,wheelUntil=0,composition,overlay,notified=false
  const active=()=>draft.layers.find(l=>l.id===draft.active)
  const selectedOp=()=>tool==='brush'?op:draft.maskOp
  function changed(){
    return !!(draft.layers.length||draft.travel.size||draft.unknown.size||composition?.added||composition?.removed)
  }
  function invalidate(){stale=true;compare=false;el('compare').classList.remove('on');redraw()}
  function record(label,apply){
    past.push({label,apply,enabled:true})
    future.length=0;wheelUntil=0
    apply(draft);sync();invalidate()
  }
  function rebuild(){
    draft=initial()
    for(const item of past)if(item.enabled)item.apply(draft)
    if(!active())draft.active=draft.layers.at(-1)?.id||0
    wheelUntil=0;sync();invalidate()
  }
  function history(back){
    if(drag||loading)return
    const item=back?past.findLast(s=>s.enabled):future.pop()
    if(!item)return
    if(back)future.push(item)
    item.enabled=!back
    rebuild()
  }
  function log(){
    if(!past.length)return toast(t('尚无绘制操作','No edits yet.'))
    const rows=past.map((s,i)=>`<label class="fs-log-item"><input type="checkbox" data-index="${i}" ${s.enabled?'checked':''}><small>${i+1}</small><span>${esc(s.label)}</span></label>`)
    dialog(t('绘制记录','Edit history'),`<p>${t('取消勾选可跳过任一步，重新勾选可恢复。依赖该图层的变换会一起重新计算。','Uncheck an edit to skip it. Check it again to restore it. Dependent layer transforms will be recalculated.')}</p><div class="fs-log-list">${rows.reverse().join('')}</div>`,[['ok',t('完成','Done'),'primary']],'history')
    $('.fs-log-list').onchange=e=>{
      const s=past[+e.target.dataset.index]
      s.enabled=e.target.checked
      const index=future.indexOf(s)
      if(index>=0)future.splice(index,1)
      if(!s.enabled)future.push(s)
      rebuild()
    }
  }
  function layerChange(label,changes,key=draft.active){
    record(label,d=>{
      if(!d.layers.some(l=>l.id===key))return
      d.active=key
      d.layers=d.layers.map(l=>l.id===key?{...l,...changes}:l)
    })
  }
  function stamp(d,steps){
    const mask=raster(d.layers)
    if(mask?.some(Boolean)){
      const label=`${t('蒙版','Mask')} · ${verb(d.maskOp)} · ${d.layers.filter(l=>!l.hidden).length}${t(' 层',' layers')}`
      steps?.push({mask,mode:d.maskOp,travel:[],label})
      for(let i=0;i<mask.length;i++)paint(d.bits,i,mask[i],d.maskOp)
    }
    d.layers=[];d.active=0
  }
  function batch(){
    const steps=[],d=initial()
    for(const item of past)if(item.enabled)item.apply(d,steps)
    stamp(d,steps)
    return steps
  }
  function sync(){
    root.querySelectorAll('[data-tool]').forEach(b=>b.classList.toggle('on',b.dataset.tool===tool))
    root.querySelectorAll('[data-action]').forEach(b=>b.classList.toggle('on',b.dataset.action===selectedOp()))
    el('mask').hidden=tool!=='mask';el('brush').hidden=tool!=='brush'
    el('pan').classList.toggle('on',pan)
    el('colour').classList.toggle('on',colours)
    el('under').hidden=!draft.layers.length
    el('range').value=radius
    el('value').textContent=radius+' m'
    root.querySelectorAll('[data-radius]').forEach(b=>b.classList.toggle('on',+b.dataset.radius===radius))
    canvas.style.cursor=pan||space?'grab':tool==='brush'?'crosshair':'default'
    syncLayers()
    redraw()
  }
  function syncLayers(){
    const layers=draft.layers,l=active(),index=layers.indexOf(l)
    el('empty').hidden=!!layers.length
    el('transform').hidden=!l
    el('count').textContent=t('蒙版图层 · ','Mask layers · ')+layers.length
    el('up').disabled=!l||index===layers.length-1
    el('down').disabled=!l||index===0
    el('copy').disabled=el('delete').disabled=!l
    const scroll=el('list').scrollTop
    const first=layers.find(x=>!x.hidden)
    el('list').innerHTML=layers.slice().reverse().map(row=>`<div class="fs-layer ${row===l?'on':''} ${row.hidden?'off':''}">
      <button class="ghost" data-visible="${row.id}" title="${t('显示或隐藏图层','Show or hide layer')}">${icon(row.hidden?'eye-off':'eye',15)}</button>
      <button class="ghost" data-layer="${row.id}" title="${esc(row.name)}"><span>${esc(row.name)}</span><small>${row===first?t('底图','Base'):blendNames[row.blend]}</small></button></div>`).join('')
    el('list').scrollTop=scroll
    if(!l)return
    el('blend').disabled=l===first||l.hidden
    el('blend').value=l.blend
    el('channel').value=l.channel
    syncDimensions(l)
  }
  function syncDimensions(l){
    for(const k of ['w','h','rotation'])el(k).value=Number(l[k].toFixed(1))
  }
  function refresh(){
    if(!stale)return
    const mask=raster(draft.layers)
    composition=composite(original,draft.bits,mask,draft.maskOp)
    const {result,added,removed,footprint}=composition
    overlay=renderPreview(original,result,mask,colours,lastMode)
    el('removed').textContent=fmt(removed)
    el('added').textContent=fmt(added)
    el('activated').textContent=draft.travel.size
    const types=split(draft.travel)
    for(const [k,n] of [['traces',types.travel.length],['stones',types.stones.length]]){
      $('b',el(k).parentElement).textContent=n
    }
    el('route').textContent=t(`待激活 ${draft.travel.size} 处`,`Queued · ${draft.travel.size}`)+(draft.unknown.size?t(` · 跳过 ${draft.unknown.size} 处`,` · Skipped ${draft.unknown.size}`):'')
    el('forget').disabled=!draft.travel.size&&!draft.unknown.size
    el('stamp').disabled=!footprint
    el('undo').disabled=$('#undo').disabled=!past.some(s=>s.enabled)
    $('span',el('log')).textContent=past.filter(s=>s.enabled).length+' / '+past.length
    el('redo').disabled=$('#redo').disabled=!future.length
    const pending=changed()
    el('reset').disabled=!pending
    if(pending!==notified){
      notified=pending
      api('fogPreview',{active:pending})
    }
    el('apply').disabled=loading||!added&&!removed&&!draft.travel.size
    stale=false
  }
  async function leave(){
    if(!panel.isConnected||loading)return false
    refresh()
    if(changed()&&!await confirmBox(t('放弃迷雾预览？','Discard fog preview?'),t('尚未应用的笔迹、蒙版与待激活传送点会被丢弃。','Unapplied strokes, masks and queued waypoints will be discarded.'),t('放弃预览','Discard preview')))return false
    dispose();onClose();return true
  }
  function dispose(){
    abort.abort()
    if(notified){notified=false;api('fogPreview',{active:false})}
    panel.remove();bar.remove();root.classList.remove('fog-editing')
    canvas.style.cursor=''
    if(state.fogEdit===editor){
      state.fogEdit=null
      $('#undo').disabled=!state.doc.canUndo
      $('#redo').disabled=!state.doc.canRedo
    }
  }
  on('exit',leave)
  on('log',log)
  on('undo',()=>history(true));on('redo',()=>history(false))
  on('pan',()=>{pan=!pan;sync()})
  on('colour',()=>{colours=!colours;invalidate();sync()})
  on('compare',()=>{compare=!compare;el('compare').classList.toggle('on',compare);redraw()})
  on('reset',()=>record(t('清空预览','Clear preview'),(d,steps)=>{Object.assign(d,initial());if(steps)steps.length=0}))
  on('forget',()=>record(t('清空待激活传送点','Clear queued waypoints'),(d,steps)=>{
    d.travel.clear();d.unknown.clear()
    if(steps)for(const s of steps){s.travel=[];s.stones=[]}
  }))
  on('stamp',()=>record(t('合并蒙版 · ','Merge masks · ')+verb(draft.maskOp),stamp))
  on('apply',async()=>{
    if(drag||loading)return
    refresh()
    const {added,removed}=composition,{travel,stones}=split(draft.travel)
    if(!added&&!removed&&!travel.length&&!stones.length)return
    const summary=t(`删除迷雾 ${fmt(removed)} 格，添加 ${fmt(added)} 格`,`Clear fog from ${fmt(removed)} cells and add fog to ${fmt(added)} cells`)
      +(travel.length?t(`，激活阿比斯痕迹 ${travel.length} 处`,`. Activate ${travel.length} Abyss Nexus sites`):'')
      +(stones.length?t(`，发现阿比斯标石 ${stones.length} 处（不改挑战）`,`. Discover ${stones.length} Abyss Cresset sites (challenges unchanged)`):'')
    if(!await confirmBox(t('应用迷雾修改','Apply fog changes'),summary+t('。\n每笔画和每次合并的蒙版会分别暂存。应用后可在操作记录中单独取消或恢复。','.\nEach stroke and merged mask will be staged as a separate edit. Use History to disable or restore them individually.'),t('应用修改','Apply changes')))return
    loading=true;panel.inert=true;bar.inert=true;el('apply').disabled=true
    try{
      const steps=batch()
      for(const step of steps)step.mask=await packFog(step.mask)
      await change('fogBatch',{steps},summary)
    }finally{loading=false;panel.inert=false;bar.inert=false;if(panel.isConnected)invalidate()}
  })
  root.querySelectorAll('[data-tool]').forEach(b=>b.onclick=()=>{tool=b.dataset.tool;pan=false;cursor=null;sync()})
  root.querySelectorAll('[data-action]').forEach(b=>b.onclick=()=>{
    if(tool==='brush')op=b.dataset.action
    else if(draft.maskOp!==b.dataset.action){
      const next=b.dataset.action
      record(t('蒙版 · ','Mask · ')+verb(next),d=>d.maskOp=next)
    }
    sync()
  })
  function setRadius(n){radius=clamp(n,10,1000);sync()}
  el('range').oninput=e=>setRadius(+e.target.value)
  root.querySelectorAll('[data-radius]').forEach(b=>b.onclick=()=>setRadius(+b.dataset.radius))
  for(const key of ['nexus','stones','traces'])el(key).onchange=()=>{
    if(!el('traces').checked&&!el('stones').checked)el('nexus').checked=false
    if(key==='nexus'&&!el('traces').checked&&!el('stones').checked){el('traces').checked=true;el('nexus').checked=true}
    if(key!=='nexus'&&el(key).checked)el('nexus').checked=true
    invalidate()
  }

  const centre=()=>{
    const g=geometry()
    return {x:coord(g.width/2,g.x0,g.scale),y:coord(g.height/2,g.y0,g.scale)}
  }
  function addLayers(layers,label){
    record(label,d=>{
      d.layers=[...d.layers,...layers];d.active=layers.at(-1).id
    })
    el('list').scrollTop=0
  }
  async function importShapes(files){
    if(!files.length||loading)return
    loading=true;el('import').disabled=true
    const layers=[],errors=[]
    try{
      for(const file of files){
        if(!panel.isConnected)return
        try{
          if(file.size>6*1024*1024)throw Error(t('单个 SVG 不得超过 6 MiB。','Each SVG must be 6 MiB or smaller.'))
          const source=await loadMaskSvg(await file.text(),t)
          const g=geometry(),span=clamp(Math.min(g.width,g.height)*.42/g.scale,30,WORLD)
          const w=Math.max(10,span*Math.min(source.aspect,1)),h=Math.max(10,span/Math.max(source.aspect,1))
          const {x,y}=centre(),shift=layers.length%6*span*.12
          layers.push({...source,id:++id,name:file.name.replace(/\.svg$/i,''),hidden:false,blend:'union',w,h,
            x:clamp(x+shift,0,WORLD),y:clamp(y+shift,0,WORLD),rotation:0})
        }catch(e){errors.push(file.name+' · '+e.message)}
      }
      if(!panel.isConnected)return
      tool='mask';pan=false
      if(layers.length)addLayers(layers,t('添加蒙版 · ','Add mask · ')+layers.map(l=>l.name).join(t('、',', ')))
      if(errors.length)await dialog(t('部分图形无法导入','Some shapes could not be imported'),'<p>'+esc(errors.join('\n'))+'</p>',undefined,'triangle-alert')
    }finally{loading=false;el('import').disabled=false;invalidate()}
  }
  on('import',()=>el('files').click())
  el('files').onchange=e=>{const files=[...e.target.files];e.target.value='';importShapes(files)}
  root.querySelectorAll('[data-shape]').forEach(b=>b.onclick=()=>{
    const [name,,shape]=presets[+b.dataset.shape]
    const svg=`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">${shape}</svg>`
    importShapes([new File([svg],name+'.svg',{type:'image/svg+xml'})])
  })
  listen(root,'dragover',e=>e.preventDefault())
  listen(root,'drop',e=>{e.preventDefault();importShapes([...e.dataTransfer.files])})
  el('list').onclick=e=>{
    const b=e.target.closest('button')
    if(!b)return
    const key=Number(b.dataset.layer||b.dataset.visible),l=draft.layers.find(r=>r.id===key)
    if(!l)return
    if(b.dataset.visible)layerChange((l.hidden?t('显示蒙版','Show mask'):t('隐藏蒙版','Hide mask'))+' · '+l.name,{hidden:!l.hidden},key)
    else {draft.active=key;syncLayers();redraw()}
  }
  function reorder(step){
    const l=active()
    if(!l)return
    record((step>0?t('上移图层','Move layer up'):t('下移图层','Move layer down'))+' · '+l.name,d=>{
      const i=d.layers.findIndex(r=>r.id===l.id),j=i+step
      if(i<0||!d.layers[j])return
      const a=d.layers.slice()
      ;[a[i],a[j]]=[a[j],a[i]]
      d.layers=a;d.active=l.id
    })
  }
  on('up',()=>reorder(1));on('down',()=>reorder(-1))
  on('delete',()=>{
    const l=active()
    if(!l)return
    record(t('删除蒙版 · ','Delete mask · ')+l.name,d=>{
      d.layers=d.layers.filter(r=>r.id!==l.id)
      d.active=d.layers.at(-1)?.id||0
    })
  })
  on('copy',()=>{
    const l=active()
    if(!l)return
    const offset=20/geometry().scale
    addLayers([{...l,id:++id,x:Math.min(l.x+offset,WORLD),y:Math.min(l.y+offset,WORLD),hidden:false,name:l.name+t(' 副本',' copy')}],t('复制蒙版 · ','Duplicate mask · ')+l.name)
  })
  on('center',()=>layerChange(t('居中蒙版 · ','Center mask · ')+active().name,centre()))
  function resize(l,w,h,lock,k='w'){
    if(lock){
      const factor=clamp(k==='w'?w/l.w:h/l.h,10/Math.min(l.w,l.h),48000/Math.max(l.w,l.h))
      return {w:l.w*factor,h:l.h*factor}
    }
    return {w:clamp(w,10,48000),h:clamp(h,10,48000)}
  }
  for(const key of ['w','h','rotation','channel','blend'])el(key).onchange=e=>{
    const l=active()
    if(!l)return
    const val=e.target.value,num=e.target.valueAsNumber
    if(key==='channel'||key==='blend')layerChange((key==='blend'?t('图层组合','Layer blend'):t('选取范围','Selection'))+' · '+l.name,{[key]:val})
    else if(!Number.isFinite(num)){syncDimensions(l);return}
    else if(key==='rotation')layerChange(t('旋转蒙版 · ','Rotate mask · ')+l.name,{rotation:num%360})
    else layerChange(t('缩放蒙版 · ','Scale mask · ')+l.name,resize(l,key==='w'?num:l.w,key==='h'?num:l.h,el('lock').checked,key))
  }

  function handles(l,g){
    const w=l.w*g.scale/2,h=l.h*g.scale/2
    return [[-w,-h],[w,-h],[w,h],[-w,h],[0,-h-25]]
  }
  function local(l,e,g){
    return rotated(e.offsetX-g.x0-l.x*g.scale,e.offsetY-g.y0-l.y*g.scale,-angle(l.rotation))
  }
  function hit(e,g){
    const l=active()
    if(l&&!l.hidden){
      const p=local(l,e,g)
      const index=handles(l,g).findIndex(([x,y])=>Math.hypot(p.x-x,p.y-y)<=9)
      if(index!==-1)return {l,index}
    }
    for(let i=draft.layers.length-1;i>=0;i--){
      const row=draft.layers[i]
      if(row.hidden)continue
      const p=local(row,e,g)
      if(Math.abs(p.x)<=row.w*g.scale/2&&Math.abs(p.y)<=row.h*g.scale/2)return {l:row,index:-1}
    }
    return null
  }
  function paintHandles(ctx,g){
    const l=active()
    if(!l||l.hidden||tool!=='mask')return
    ctx.save();ctx.translate(g.x0+l.x*g.scale,g.y0+l.y*g.scale);ctx.rotate(angle(l.rotation))
    const w=l.w*g.scale,h=l.h*g.scale
    ctx.strokeStyle='#172027';ctx.lineWidth=2.5
    ctx.strokeRect(-w/2,-h/2,w,h)
    ctx.beginPath();ctx.moveTo(0,-h/2);ctx.lineTo(0,-h/2-25);ctx.stroke()
    ctx.strokeStyle='#fce0a5';ctx.setLineDash([6,4]);ctx.lineWidth=1.5;ctx.strokeRect(-w/2,-h/2,w,h)
    ctx.setLineDash([]);ctx.stroke()
    ctx.fillStyle='#f8d494';ctx.strokeStyle='#191d1f'
    handles(l,g).forEach(([x,y],i)=>{
      ctx.beginPath()
      if(i===4)ctx.arc(x,y,6,0,7)
      else ctx.rect(x-5,y-5,10,10)
      ctx.fill();ctx.stroke()
    })
    ctx.restore()
  }
  function transform(e){
    const {l,index,g,start}=drag,p=local(l,e,g)
    if(index===4)return {rotation:Math.round(l.rotation+Math.atan2(p.x,-p.y)*180/Math.PI)%360}
    if(index===-1)return {x:clamp(l.x+(e.offsetX-start.x)/g.scale,0,WORLD),y:clamp(l.y+(e.offsetY-start.y)/g.scale,0,WORLD)}
    const [hx,hy]=handles(l,g)[index]
    const w=Math.max(1,(p.x+hx)*Math.sign(hx)/g.scale),h=Math.max(1,(p.y+hy)*Math.sign(hy)/g.scale)
    const dims=resize(l,w,h,el('lock').checked&&!e.altKey,w/l.w>=h/l.h?'w':'h')
    const shift=rotated((dims.w-l.w)*Math.sign(hx)/2,(dims.h-l.h)*Math.sign(hy)/2,angle(l.rotation))
    return {...dims,x:clamp(l.x+shift.x,0,WORLD),y:clamp(l.y+shift.y,0,WORLD)}
  }

  function world(e,g=geometry()){
    return {x:(e.offsetX-g.x0)/g.scale,y:(e.offsetY-g.y0)/g.scale}
  }
  function pointAt(e){return {x:e.offsetX,y:e.offsetY}}
  function stop(e){e.stopImmediatePropagation();e.preventDefault()}
  function begin(e){
    stop(e)
    if(drag||loading||e.button>1)return
    const g=geometry(),p=world(e,g)
    const hitLayer=tool==='mask'?hit(e,g):null
    const start=pointAt(e),base={pid:e.pointerId,g,start}
    canvas.setPointerCapture(e.pointerId)
    if(pan||space||e.button===1||(tool==='mask'&&!hitLayer)){
      drag={...base,kind:'pan'}
      canvas.style.cursor='grabbing'
      return
    }
    if(compare){compare=false;el('compare').classList.remove('on')}
    if(hitLayer){
      draft.active=hitLayer.l.id;syncLayers()
      drag={...base,...hitLayer,kind:'transform',before:draft.layers}
      redraw()
      return
    }
    if(p.x<0||p.y<0||p.x>WORLD||p.y>WORLD)return
    const region=blank(),keys=new Set(),unknown=new Set()
    const paintPath=stroke(draft.bits,op,radius,p,el('nexus').checked?points.filter(chosen):null,keys,unknown,region)
    drag={...base,kind:'stroke',paintPath,keys,unknown,region,op,radius}
    for(const k of keys)draft.travel.add(k)
    for(const k of unknown)draft.unknown.add(k)
    cursor=start;invalidate()
  }
  function motion(e){
    stop(e)
    cursor=pointAt(e)
    const g=geometry(),p=world(e,g)
    $('#coords',root).textContent=p.x>=0&&p.x<WORLD&&p.y>=0&&p.y<WORLD?`X  ${Math.round(p.x+WEST)}     Z  ${Math.round(NORTH-p.y)}`:''
    if(!drag){
      const found=tool==='mask'&&hit(e,g)
      canvas.style.cursor=pan||space?'grab':tool==='brush'?'crosshair':!found?'grab':found.index===4?'crosshair':found.index<0?'move':found.index%2?'nesw-resize':'nwse-resize'
      redraw();return
    }
    if(drag.pid!==e.pointerId)return
    const dx=e.offsetX-drag.start.x,dy=e.offsetY-drag.start.y
    if(drag.kind==='pan'){
      const {center,scale,zoom}=drag.g
      moveTo(center[0]-dx/(scale*WORLD),center[1]-dy/(scale*WORLD),zoom)
    }else if(drag.kind==='stroke'){
      drag.paintPath(p)
      for(const k of drag.keys)draft.travel.add(k)
      for(const k of drag.unknown)draft.unknown.add(k)
      invalidate()
    }else if(drag.changes||Math.hypot(dx,dy)>1){
      drag.changes=transform(e)
      draft.layers=drag.before.map(l=>l===drag.l?{...l,...drag.changes}:l)
      syncDimensions(active());invalidate()
    }
  }
  function finish(cancel=false){
    const job=drag
    if(!job)return
    drag=null
    if(canvas.hasPointerCapture(job.pid))canvas.releasePointerCapture(job.pid)
    if(cancel){rebuild();return}
    if(job.kind==='stroke'){
      const {keys,unknown,region,radius,op}=job
      const {travel,stones}=split(keys)
      const label=`${t('画笔','Brush')} · ${verb(op)} · ${radius} m`+(travel.length?t(' · 痕迹 ',' · Nexuses ')+travel.length:'')+(stones.length?t(' · 标石 ',' · Cressets ')+stones.length:'')
      const apply=(d,steps)=>{
        for(let i=0;i<region.length;i++)if(region[i])paint(d.bits,i,region[i],op)
        for(const k of keys)d.travel.add(k)
        for(const k of unknown)d.unknown.add(k)
        steps?.push({label,mask:region,mode:op,travel,stones})
      }
      // The live stroke is already on the canvas. Replaying it now would invert it twice.
      past.push({label,apply,enabled:true});future.length=0;invalidate()
    }else if(job.kind==='transform'&&job.changes){
      const text=job.index<0?t('移动蒙版','Move mask'):job.index===4?t('旋转蒙版','Rotate mask'):t('缩放蒙版','Scale mask')
      layerChange(text+' · '+job.l.name,job.changes,job.l.id)
    }
    sync()
  }
  listen(canvas,'pointerdown',begin)
  listen(canvas,'pointermove',motion)
  listen(canvas,'pointerup',e=>{
    stop(e)
    if(drag?.pid===e.pointerId){motion(e);finish()}
  })
  listen(canvas,'pointerleave',e=>{e.stopImmediatePropagation();cursor=null;redraw()})
  for(const type of ['pointercancel','lostpointercapture'])listen(canvas,type,e=>{
    e.stopImmediatePropagation()
    if(drag?.pid===e.pointerId)finish(true)
  })
  listen(canvas,'contextmenu',stop)
  listen(canvas,'wheel',e=>{
    if(drag){stop(e);return}
    const l=active()
    if(!e.ctrlKey||tool!=='mask'||!l)return
    stop(e)
    const ratio=Math.exp(-e.deltaY*.0016)
    const dims=resize(l,l.w*ratio,l.h*ratio,true)
    const now=performance.now()
    if(now<wheelUntil&&past.at(-1)?.wheel===l.id)past.pop()
    layerChange(t('缩放蒙版 · ','Scale mask · ')+l.name,dims)
    past.at(-1).wheel=l.id;wheelUntil=now+350
  })
  listen(document,'keydown',e=>{
    if(!root.isConnected||$('#modal').open||loading)return
    if(e.key==='Escape'){stop(e);if(drag)finish(true);else leave();return}
    if(e.target.matches('input:not([type=checkbox]):not([type=range]),select,textarea'))return
    if(e.code==='Space'){stop(e);space=true;canvas.style.cursor='grab';redraw()}
    else if(e.ctrlKey&&['z','y'].includes(e.key.toLowerCase())){stop(e);history(e.key.toLowerCase()==='z'&&!e.shiftKey)}
    else if(tool==='mask'&&e.key==='Delete'&&!drag){stop(e);el('delete').click()}
    else if(tool==='brush'&&['[',']'].includes(e.key)&&!drag){stop(e);setRadius(radius+(e.key==='['?-10:10))}
  })
  listen(document,'keyup',e=>{if(e.code==='Space'){space=false;redraw()}})
  listen(window,'blur',()=>{space=false;if(drag)finish()})

  function drawFog(ctx,g,mode){
    if(lastMode!==mode){stale=true;lastMode=mode}
    refresh()
    if(compare)return false
    ctx.save()
    ctx.imageSmoothingEnabled=false
    ctx.beginPath();ctx.rect(g.x0,g.y0,g.scale*WORLD,g.scale*WORLD);ctx.clip()
    ctx.drawImage(overlay,g.x0+offsetX*g.scale,g.y0+offsetY*g.scale,WORLD*g.scale,WORLD*g.scale)
    ctx.restore()
    return true
  }
  function drawTools(ctx,g){
    if(compare)return
    ctx.save()
    for(const p of points){
      const marked=draft.travel.has(p.key)
      if(!marked&&(!el('nexus').checked||!chosen(p)||tool!=='brush'))continue
      const x=g.x0+p.x*g.scale,y=g.y0+p.y*g.scale
      if(x<0||y<0||x>g.width||y>g.height)continue
      ctx.beginPath();ctx.arc(x,y,marked?18:15,0,Math.PI*2)
      ctx.strokeStyle=marked?'#8fffc4':p.done?'#6fa386':!p.key?'#777':p.stone?'#cea7ff':'#7fdef1'
      ctx.lineWidth=marked?3:1.4;ctx.stroke()
      if(marked){
        ctx.beginPath();ctx.arc(x+12,y-12,8,0,Math.PI*2);ctx.fillStyle='#214938';ctx.fill()
        ctx.beginPath();ctx.moveTo(x+8,y-12);ctx.lineTo(x+11,y-9);ctx.lineTo(x+16,y-15);ctx.lineWidth=2;ctx.stroke()
      }
    }
    paintHandles(ctx,g)
    if(tool==='brush'&&cursor&&!pan&&!space&&drag?.kind!=='pan'){
      const {x,y}=cursor,r=radius*g.scale
      ctx.beginPath();ctx.arc(x,y,r,0,Math.PI*2)
      ctx.fillStyle=op==='add'?'#73c8ff27':'#fbe1a41f';ctx.fill()
      ctx.strokeStyle='#151b21';ctx.lineWidth=3;ctx.stroke()
      ctx.strokeStyle=op==='add'?'#9ddaff':'#ffe0a0';ctx.lineWidth=1.5;ctx.stroke()
      ctx.beginPath();ctx.moveTo(x-4,y);ctx.lineTo(x+4,y);ctx.moveTo(x,y-4);ctx.lineTo(x,y+4);ctx.stroke()
    }
    ctx.restore()
  }
  let lastMode='shadow'
  const editor={drawFog,drawTools,dispose,leave,history,log}
  state.fogEdit=editor
  sync();invalidate()
  return editor
}
