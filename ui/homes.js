import { $, esc, icon, api, json, change, dialog, confirmBox, state, toast } from './app.js'
import { t, english } from './i18n.js'
import { editPaths, editSurfaces, pathArtwork } from './home-finishes.js'
import { frameFor, zoomAt, placedAt, placementArgs, objectMatches } from './home-layout.js'

let source='',view,sequence=0
const initial=()=>({plot:0,selected:-1,filter:'',floor:'',editable:false,snap:false,frame:null,scroll:0})
const format=n=>Number(n.toFixed(4))
const kindName=key=>t(['未知','地板','墙','立柱','饰面','窗','门','家具','屋顶','烟囱','楼梯','栏杆','线脚','地基','小径','岩壁','梯子','木板'],
  ['Unknown','Floor','Wall','Pillar','Surface','Window','Door','Furniture','Roof','Chimney','Stairs','Railing','Molding','Foundation','Path','Cliff','Ladder','Plank'])[key||0]||'#'+key
const houseKind=p=>!p.active?t('未获得','Not owned'):p.freeBuild?t('自由建造','Free build'):
  ({Small:t('小型住宅','Small house'),Medium:t('中型住宅','Medium house'),Large:t('大型住宅','Large house')})[p.kind]||t('已拥有','Owned')
const button=(id,glyph,label,cls='')=>`<button data-act="${id}" class="${cls}" title="${esc(label)}">${icon(glyph,16)}${esc(label)}</button>`
const mini=(id,glyph,label)=>`<button data-act="${id}" title="${esc(label)}" aria-label="${esc(label)}">${icon(glyph,17)}</button>`

export async function homes(root){
  const ticket=++sequence,current=state.doc.file.path+'|'+state.config.dlc
  if(source!==current){view=initial();source=current}
  const [{plots,selected,rows,limit,finishes},catalog,names]=await Promise.all([
    api('homes',{plot:view.plot}),json('housing-objects'),json('knowledge')
  ])
  if(ticket!==sequence||state.tab!=='homes')return
  const p=plots.find(item=>item.key===selected)
  if(!p){root.textContent=t('存档中没有可识别的住宅。','No recognized plots in this save.');return}
  if(view.plot!==selected)view={...initial(),plot:selected}
  const free=p.freeBuild,editable=free&&p.canImport,others=plots.filter(a=>a.key!==p.key&&a.freeBuild)
  const plotName=a=>names[a.knowledge]||({1000257:t('埃尔南德住宅','Hernand home'),1000258:t('佩伦住宅','Pailune home')})[a.key]||t('住宅地块','Plot')+' #'+a.key
  const name=key=>(english()?catalog[key]?.en:catalog[key]?.name)||catalog[key]?.code||kindName(catalog[key]?.kind)+' #'+key
  const count=p.counts
  const floors=[...new Set(rows.map(r=>r.floor??0))].sort((a,b)=>a-b)
  if(view.floor!==''&&!floors.includes(+view.floor))view.floor=''
  const available=rows.map((r,i)=>({...r,i}))
  const matchesFloor=r=>view.floor===''||r.floor===+view.floor
  const picked=()=>available[view.selected]
  if(!picked()||!matchesFloor(picked()))view.selected=(available.find(o=>o.editable&&matchesFloor(o))||available.find(matchesFloor))?.i??-1
  const wrap=document.createElement('div')
  wrap.className='homes'
  root.replaceChildren(wrap)
  const el=s=>$(s,wrap)
  const on=(id,handler)=>{const b=el(`[data-act="${id}"]`);if(b)b.onclick=handler}
  const gridLabel=free?t('地块局部坐标','Plot coordinates'):t('世界坐标','World coordinates')
  const canConvert=p.canImport&&!free
  const warning=!p.active?p.canActivate?t('启用地块可登记住宅并习得地点知识。','Activating registers the home and teaches its location.'):t('请先在游戏中获得此住宅。','Acquire this home in the game first.'):
    !free&&p.placed&&state.config.dlc?t('可移动独立家具。如需切换到自由建造，请先在游戏内收回全部摆设。','Move independent furniture here. Retrieve all furnishings in the game before switching to free build.'):
    !free&&!state.config.dlc?t('本体模式可调整独立家具。自由建造需启用未知征途。','Base mode supports moving independent furniture. Free build requires the expansion.'):
    free?t('拖动摆设可预览，点「应用」后暂存。布局不扣除背包物品，不检查碰撞或支撑。','Drag furniture to preview. Apply to stage the change. Inventory, collisions and support are not checked.'):
    t('空房可切换到自由建造，或从文件、其他地块导入布局。','Convert this empty home or import a layout from a file or another plot.')
  wrap.innerHTML=`<aside class="hm-sites">
    <header><h2>${icon('house',21)}${t('自建房','Housing')}</h2>
    <small>${t('已拥有地块','Owned plots')} · ${plots.filter(a=>a.active).length} / ${plots.length}</small></header>
    <div class="hm-plots">${plots.map(a=>`<button data-plot="${a.key}" aria-pressed="${a.key===p.key}" class="${a.active?'owned':''}">
      ${icon(a.freeBuild?'hammer':a.active?'house':'circle-dashed',17)}<span>${esc(plotName(a))}<small>${houseKind(a)}${a.active?' · '+a.placed:''}</small></span></button>`).join('')}</div>
    </aside>
    <section class="hm-main">
      <header><div><h2>${esc(plotName(p))}</h2><small>${houseKind(p)} · #${p.key}</small></div>
      <div class="hm-actions">${p.canActivate?button('activate','plus',t('启用地块','Activate'),'primary'):''}
        ${canConvert?button('create','hammer',t('开始自建','Free build'),'primary'):''}
        ${p.canRotate?button('rotate','rotate-cw','180°'):''}
        ${p.canImport?button('import','upload',t('导入','Import')):''}
        ${p.canImport&&others.length?button('copy','copy',t('从地块复制','Copy from')):''}
        ${free?button('export','download',t('导出布局','Export')):''}</div>
      </header>
      <div class="hm-stats"><b>${t('已放置','Placed')} ${p.placed}${free?' / '+limit:''}</b>
      ${free?`<span>${t('结构','Structures')} ${count.structures}</span><span>${t('家具','Decorations')} ${count.decorations}</span><span>${t('房间','Rooms')} ${count.rooms}</span><span>${t('小径','Paths')} ${count.pathTiles}</span>`:
      `<span>${t('可编辑','Editable')} ${rows.filter(r=>r.editable).length}</span>`}</div>
      <div class="hm-stage">
        <svg class="hm-plan" xmlns="http://www.w3.org/2000/svg" aria-label="${t('住宅俯视图','Floor plan')}"></svg>
        <div class="hm-scale">${gridLabel} · 1 m <span></span></div>
        <div class="hm-zoom">${mini('out','minus',t('缩小','Zoom out'))}${mini('reset','focus',t('适合窗口','Fit'))}${mini('in','plus',t('放大','Zoom in'))}</div>
        ${!rows.length&&!finishes?.paths.length?`<div class="hm-empty">${icon('house',34)}${p.active?t('暂无摆设','No placed furnishings'):t('尚未获得','Not owned')}</div>`:''}
      </div>
      <div class="hm-plan-tools">
        ${editable&&finishes?button('paths','paintbrush',t('铺设小径','Paths')):''}
        ${editable&&finishes?.surfaces.length?button('surface','layers',t('房间与墙面','Finishes')):''}
        ${free?`<select class="hm-floor" aria-label="${t('楼层','Floor')}"><option value="">${t('所有楼层','All floors')}</option>${floors.map(f=>`<option value="${f}">${t('楼层','Floor')} ${f}</option>`).join('')}</select>`:''}
        <label><input type="checkbox" class="hm-snap" ${view.snap?'checked':''}>${t('对齐 0.5 m','Snap 0.5 m')}</label>
        <span>${t('滚轮缩放 · 拖动平移','Wheel to zoom · Drag to pan')}</span>
      </div>
      <p class="hm-tip">${warning}</p>
    </section>
    <aside class="hm-objects">
      <header><h3>${t('摆设与部件','Objects')}</h3>${editable?button('add','plus',t('添加家具','Add furniture'),'primary'):''}</header>
      <div class="hm-filter"><input type="search" placeholder="${t('名称或编号','Name or ID')}" value="${esc(view.filter)}">
        <label><input class="hm-editable" type="checkbox" ${view.editable?'checked':''}>${t('可改','Editable')}</label></div>
      <div class="hm-list"></div><div class="hm-info"></div>
    </aside>`
  for(const b of wrap.querySelectorAll('[data-plot]'))b.onclick=()=>{
    if(+b.dataset.plot!==p.key){view={...initial(),plot:+b.dataset.plot};return homes(root)}
  }
  el('[aria-pressed="true"]')?.scrollIntoView({block:'nearest'})
  const commit=async(action,payload,label,reset=false)=>{
    const previous=view
    if(reset)view={...initial(),plot:p.key}
    if(!await change('editHome',{plot:p.key,action,...payload},label+' · '+plotName(p)))view=previous
  }
  on('activate',async()=>{
    const label=t('启用住宅地块','Activate plot')
    if(await confirmBox(label,plotName(p)+' · '+warning))await commit('activate',{},label,true)
  })
  function replaceWarning(){
    return plotName(p)+t(' 将被替换为自由建造布局。建议先导出原布局。不会从背包扣除材料，也不会返还旧家具。',' will be replaced by a free-build layout. Export your current layout first. No materials will be consumed or old furnishings refunded.')
  }
  on('create',async()=>{
    const label=t('切换到自由建造','Switch to free build')
    if(await confirmBox(label,plotName(p)+t(' 的预制住宅将被替换为空白自建房。可在操作记录中撤销。',' will change from a prefab to an empty free-build plot. Undo this in History.')))await commit('create',{},label,true)
  })
  on('import',async()=>{
    const info=await api('importHouseFile')
    if(!info)return
    const label=t('导入自建房布局','Import house layout')
    if(await confirmBox(label,info.name+' · '+info.counts.placed+' / '+limit+' · '+replaceWarning()))await commit('import',{data:info.data},label,true)
  })
  on('export',async()=>{if(await api('exportHouseFile',{plot:p.key}))toast(t('已导出住宅布局','House layout exported'))})
  on('copy',async()=>{
    const label=t('复制自建房布局','Copy house layout')
    const result=dialog(label,`<p>${esc(replaceWarning())}</p><select id="hm-source">${others.map(a=>`<option value="${a.key}">${esc(plotName(a))} · ${a.placed}</option>`).join('')}</select>`,
      [['',t('取消','Cancel')],['copy',t('复制并替换','Copy and replace'),'primary']],'house')
    const from=$('#hm-source')
    if(await result==='copy')await commit('copy',{source:+from.value},label,true)
  })
  on('rotate',async()=>{
    const label=t('整屋旋转 180°','Rotate house 180°')
    if(await confirmBox(label,plotName(p)+t(' 的建筑、家具和小径将绕地块中心旋转。',' will rotate around the plot center, including structures, furniture and paths.')))await commit('rotate',{},label,true)
  })
  on('paths',()=>editPaths(finishes,catalog,name,rows,commit))
  on('surface',()=>editSurfaces(finishes,catalog,name,commit))
  const yard=pathArtwork(finishes,catalog)
  const plan=el('.hm-plan'),list=el('.hm-list'),info=el('.hm-info')
  const homeFrame=()=>({...frameFor(rows,free),zoom:1})
  view.frame??=homeFrame()
  let draft=null,drag=null
  function world(e){
    const pt=new DOMPoint(e.clientX,e.clientY).matrixTransform(plan.getScreenCTM().inverse())
    return {x:pt.x,z:-pt.y}
  }
  function renderPlan(){
    const {x,z,w,h,zoom}=view.frame
    const a=w/zoom,b=h/zoom
    plan.setAttribute('viewBox',`${x-a/2} ${-z-b/2} ${a} ${b}`)
    const size=Math.max(.048,Math.min(.38,w/zoom*.0115))
    const span=Math.max(a,b)*3
    const shape=(r,active=false)=>{
      const part=catalog[r.key],furniture=part?.kind===7||r.editable
      const label=name(r.key)+' · #'+r.key+' · '+format(r.x)+', '+format(r.y)+', '+format(r.z)
      const color=active?'#ffe8a8':r.editable?'#83cdbe':furniture?'#bdb9b0':'#b6a078'
      // Anchor locations and heading only. Model footprints are not in the save.
      return `<g transform="translate(${r.x} ${-r.z}) rotate(${r.yaw}) scale(${size})" data-pin="${r.i}" class="${r.editable?'movable':''}">
        <title>${esc(label)}</title><circle r="1.45" fill="transparent"/>
        ${active?'<circle r="1.52" fill="#edc37130" stroke="#f6cc78" stroke-width=".17"/>':''}
        ${furniture?`<circle r=".93" stroke="#111b1d" stroke-width=".15" fill="${color}"/><path d="M-.38 .35 0 -.6 .38 .35 Z" fill="#242825"/>`:
          `<rect x="-.84" y="-.84" width="1.68" height="1.68" fill="#302c24" stroke="${color}" stroke-width=".22"/>`}</g>`
    }
    plan.innerHTML=`<defs><pattern id="hm-grid" width="1" height="1" patternUnits="userSpaceOnUse"><path d="M0 1 V0 H1" fill="none" stroke="#678c88" opacity=".32" stroke-width=".045"/></pattern></defs>
      <rect x="${x-span}" y="${-z-span}" width="${span*2}" height="${span*2}" fill="url(#hm-grid)"/>
      ${free?'<rect x="-14" y="-12" width="28" height="24" fill="#86b8aa0b" stroke="#87af9b" stroke-width=".075" stroke-dasharray=".22 .15"/><path d="M-14 0 H14 M0 -12 V12" stroke="#88ab9f" stroke-width=".036" opacity=".45"/>':''}
      ${yard}
      ${available.filter(r=>matchesFloor(r)&&r.i!==view.selected).map(r=>shape(r)).join('')}
      ${draft&&matchesFloor(draft)?shape(draft,true):''}`
    el('.hm-scale span').textContent=' · '+Math.round(zoom*100)+'%'
  }
  function resetZoom(){view.frame=homeFrame();renderPlan()}
  on('reset',resetZoom)
  function zoom(at,delta){view.frame=zoomAt(view.frame,at,delta);renderPlan()}
  on('in',()=>zoom(view.frame,-260))
  on('out',()=>zoom(view.frame,260))
  plan.onwheel=e=>{e.preventDefault();if(!drag)zoom(world(e),Math.max(-400,Math.min(e.deltaY,400)))}
  el('.hm-snap').onchange=e=>{view.snap=e.target.checked}
  function renderList(){
    const results=available.filter(r=>matchesFloor(r)&&(!view.editable||r.editable)&&objectMatches(catalog[r.key],r.key,view.filter))
    list.innerHTML=results.map(r=>`<button data-row="${r.i}" class="${r.i===view.selected?'on':''}">
      ${icon(r.editable?'move':'square',15)}<span>${esc(name(r.key))}</span><small>#${r.key} · ${r.index+1}</small></button>`).join('')||
      `<p>${t('无匹配部件','No matching objects')}</p>`
    list.scrollTop=view.scroll
  }
  list.onscroll=()=>{if(list.isConnected)view.scroll=list.scrollTop}
  list.onclick=e=>{const row=e.target.closest('[data-row]');if(row)select(+row.dataset.row,true)}
  el('.hm-filter input').oninput=e=>{view.filter=e.target.value;view.scroll=0;renderList()}
  el('.hm-editable').onchange=e=>{view.editable=e.target.checked;view.scroll=0;renderList()}
  if(el('.hm-floor')){
    el('.hm-floor').value=view.floor
    el('.hm-floor').onchange=e=>{
      view.floor=e.target.value
      view.scroll=0
      const next=available.filter(matchesFloor)
      select(next.find(r=>r.editable)?.i??next[0]?.i??-1)
    }
  }
  function select(i,center=false){
    view.selected=i
    if(center&&picked())Object.assign(view.frame,{x:picked().x,z:picked().z})
    renderList();renderInfo();renderPlan()
    $('.on',list)?.scrollIntoView({block:'nearest'})
  }
  function inputs(o){
    const field=(key,label,min,max)=>`<label>${label}<input required type="number" step="${key==='floor'?1:'any'}" name="${key}" min="${min}" max="${max}" value="${o[key]}"></label>`
    return `<div class="hm-coords">${field('x','X',free?-14:o.x-37,free?14:o.x+37)}${field('z','Z',free?-12:o.z-37,free?12:o.z+37)}
      ${field('y',t('高度 Y','Height Y'),free?-20:o.y-20,free?20:o.y+20)}${field('yaw',t('朝向 °','Angle °'),-360,360)}
      ${free?field('floor',t('楼层','Floor'),-10,10):''}</div>`
  }
  function values(parent,report=true){
    const result={}
    for(const input of parent.querySelectorAll('.hm-coords input')){
      if(!input.checkValidity()){if(report)input.reportValidity();return null}
      result[input.name]=input.valueAsNumber
    }
    return result
  }
  function renderInfo(){
    const row=picked()
    draft=row?{...row}:null
    if(!row){info.innerHTML='';return}
    const k=catalog[row.key],ok=row.editable&&(!free||editable)
    info.innerHTML=`<div class="hm-name"><span>${esc(name(row.key))}</span>${mini('locate','focus',t('定位部件','Locate object'))}</div>
      <small>${kindName(k?.kind)} · #${row.key} ${k?.item?' · '+t('物品','Item')+' #'+k.item:''}</small>
      ${ok?`${inputs(row)}<div class="hm-buttons">${button('move','check',t('应用','Apply'),'primary')}
        ${mini('revert','undo-2',t('重置预览','Reset preview'))}
        ${free?button('duplicate','copy',t('复制','Duplicate'))+mini('remove','trash-2',t('移除','Remove')):''}</div>`:
        `<p>X ${format(row.x)} · Y ${format(row.y)} · Z ${format(row.z)} · ${format(row.yaw)}°</p>
        <p>${esc(row.note||t('结构或关联部件仅随布局整体编辑。','Structural or linked parts are edited with the entire layout.'))}</p>`}`
    on('locate',()=>{Object.assign(view.frame,{x:row.x,z:row.z});renderPlan()})
    if(!ok)return
    for(const input of info.querySelectorAll('input'))input.oninput=()=>{
      const next=values(info,false)
      if(next){Object.assign(draft,next);renderPlan()}
    }
    on('revert',()=>{renderInfo();renderPlan()})
    const save=async(action,label)=>{
      const next=values(info)
      if(!next)return
      if(action==='duplicate'&&row.x===next.x&&row.z===next.z&&row.y===next.y&&
          !await confirmBox(label,t('新家具将与原件重叠。可以先拖动预览位置再复制。','The copy will overlap the original. Drag the preview to a new position before duplicating to avoid overlap.'),t('仍然复制','Duplicate anyway')))return
      const old=view.selected
      if(action==='duplicate')view.selected=rows.filter(r=>r.list===row.list).length
      if(free&&view.floor!==''&&+view.floor!==next.floor)view.floor=''
      const success=await change('editHome',{plot:p.key,...placementArgs(row,next,free,action)},label+' · '+name(row.key))
      if(!success)view.selected=old
    }
    on('move',()=>save(free?'move':'prefab',t('调整摆设','Move furnishing')))
    on('duplicate',()=>save('duplicate',t('复制摆设','Duplicate furnishing')))
    on('remove',async()=>{
      const label=t('移除摆设','Remove furnishing')
      if(await confirmBox(label,name(row.key)+t(' 将从当前布局移除，不返还至背包。',' will be removed from this layout without returning the item to inventory.')))
        await commit('remove',placementArgs(row,{},true,'remove'),label+' · '+name(row.key))
    })
  }
  function movePreview(v){
    Object.assign(draft,v)
    for(const key of ['x','z'])$(`[name="${key}"]`,info).value=draft[key]
    renderPlan()
  }
  plan.onpointerdown=e=>{
    if(e.button!==0||drag)return
    const pin=e.target.closest('[data-pin]'),at=world(e)
    if(pin&&+pin.dataset.pin!==view.selected)select(+pin.dataset.pin)
    const move=pin&&draft?.editable&&(!free||editable)
    drag={id:e.pointerId,move,at,from:move?{x:draft.x,z:draft.z}:{...view.frame},client:[e.clientX,e.clientY]}
    plan.setPointerCapture(e.pointerId)
  }
  plan.onpointermove=e=>{
    if(!drag||drag.id!==e.pointerId||Math.hypot(e.clientX-drag.client[0],e.clientY-drag.client[1])<2&&!drag.started)return
    drag.started=true
    const at=world(e),dx=at.x-drag.at.x,dz=at.z-drag.at.z
    if(drag.move)movePreview(placedAt({x:drag.from.x+dx,z:drag.from.z+dz},free,view.snap ? .5 : 0))
    else{view.frame.x-=dx;view.frame.z-=dz;renderPlan()}
  }
  plan.onpointerup=e=>{if(drag?.id===e.pointerId)drag=null}
  plan.onpointercancel=plan.onlostpointercapture=e=>{
    if(drag?.id!==e.pointerId)return
    if(drag.move)movePreview(drag.from)
    else{view.frame=drag.from;renderPlan()}
    drag=null
  }
  renderList();renderInfo();renderPlan()
  on('add',async()=>{
    if(p.placed>=limit)return toast(t('已达到摆放上限。','This layout is at the placement limit.'))
    const objects=Object.entries(catalog).filter(([,o])=>o.kind===7)
    const start={...placedAt(view.frame,true,view.snap ? .5 : 0),y:0,yaw:0,floor:+view.floor||0}
    const label=t('添加家具','Add furniture')
    const result=dialog(label,`<div class="hm-picker"><input type="search" placeholder="${t('搜索名称、物品编号、部件编号','Search name, item ID or object ID')}">
      <select size="7" aria-label="${label}"></select><small></small>${inputs(start)}
      <p>${t('坐标相对于地块中心。添加前请核对高度和楼层，家具不会从背包扣除。','Coordinates are relative to the plot center. Check height and floor before placing. Inventory will not be consumed.')}</p></div>`,
      [['',t('取消','Cancel')],['add',label,'primary']],'house')
    const picker=$('.hm-picker'),query=$('input',picker),select=$('select',picker),add=$('#modal [data-close="add"]')
    const detail=()=>{const obj=catalog[select.value];$('small',picker).textContent=obj?(obj.item?t('物品','Item')+' #'+obj.item+' · ':'')+obj.code:t('无匹配家具','No matching furniture')}
    query.oninput=()=>{
      const results=objects.filter(([key,o])=>objectMatches(o,key,query.value))
      select.innerHTML=results.map(([key])=>`<option value="${key}">${esc(name(key))} · #${key}</option>`).join('')
      select.selectedIndex=results.length?0:-1;add.disabled=!results.length;detail()
    }
    select.onchange=detail;query.oninput();query.focus()
    add.onclick=()=>{if(select.value&&values(picker))$('#modal').close('add')}
    if(await result!=='add')return
    const key=+select.value,position=values(picker)
    if(!key||!position)return
    const previous=view
    view={...view,selected:rows.filter(r=>r.list==='_housingObjectSaveDataList').length,filter:'',floor:'',editable:false}
    if(!await change('editHome',{plot:p.key,...placementArgs({key},position,true,'add')},label+' · '+name(key)))view=previous
  })
}
