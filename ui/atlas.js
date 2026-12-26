import { $, esc, icon, api, json, change, dialog, confirmBox, state, toast } from './app.js'
import { fogImage } from './fog.js'
import { openFogStudio, packFog } from './fog-studio.js'
import { setMapExtent, originalGrid, SIDE, WORLD, WEST, NORTH, blank } from './fog-grid.js'
import { placeNames } from './records.js'
import { editOccupation, occupationLabel } from './realm.js'
import { t, english, locale } from './i18n.js'
import { bossGroup, bossMarkers, encounterGroup, encounterMarkers, isBoss, isWaypoint, markerState } from './map-markers.js'

const host='https://world.pywel.local/'
const categoryList=()=>[
  [t('阿比斯痕迹','Abyss Nexuses'),'waypoints','#84dfea',[21]],[t('阿比斯标石','Abyss Cressets'),'hexagon','#cda5ff',[22]],
  [t('地图首领','Map bosses'),'skull','#ff8372',[encounterGroup]],
  [t('首领复战点','Boss rematches'),'swords','#f0a5cf',[bossGroup]],
  [t('宝箱','Chests'),'vault','#ffd58b',[18]],[t('洞穴','Caves'),'mountain','#eadbc3',[3]],
  [t('钟楼','Bell Towers'),'bell','#ffd295',[20]],[t('尖塔与圣所','Spires & Sanctums'),'church','#c8b5fa',[4,5,6,7]],
  [t('营火','Campfires'),'flame','#ff9d72',[9]],[t('工坊与水井','Workshops & Wells'),'anvil','#f3cf95',[10,11,12,13,14,15,16,17]],
  [t('矿物','Minerals'),'pickaxe','#a8c5fb',Array.from({length:13},(_,i)=>23+i)],
  [t('城镇与据点','Towns & Outposts'),'castle','#d9e7ab',[0]],[t('地区','Regions'),'map','#aad9b0',[1]],
  [t('隐藏空间','Hidden Areas'),'key-round','#efb2c2',[2]],[t('阿比斯','Abyss'),'sparkles','#c9beff',[8]],
  [t('我的标注','My Pins'),'pin','#ffa288',[-1]]
]

const specialList=()=>[[t('角色位置','Player Position'),'navigation','#fff5da'],[t('游戏目的地','Destination'),'flag','#ff8063'],[t('地图选点','Selected Point'),'map-pin','#f6d584']]
const cities=[1000016,1002220,1000258,1002172,1002247,1002376,1002461,1002433,1006809,1006924,1005571,1006927,1005585]
const defaultGroups=new Set([21,22,encounterGroup,bossGroup,18,3,20,4,-1])
const init=()=>({active:null,filter:'all',dlcOnly:false,zoom:4.4,fogMode:'shadow',search:'',focus:null,center:null,scroll:0,radius:250,traces:true,stones:false})
let view=init(),release=()=>{},source,base,baseLocale
export function resetMap(){release();view=init()}
const px=(x,z)=>[(x-WEST)/WORLD,(NORTH-z)/WORLD]
const clamp=(x,min,max)=>Math.max(min,Math.min(x,max))
const n=x=>Math.round(x).toLocaleString(locale())
function image(url){const img=new Image(); img.src=url;return img.decode().then(()=>img)}
async function load(categories,special){
  const groupToCat=new Map(categories.flatMap((v,i)=>v[3].map(g=>[g,i])))
  const [map,mini,nodes,regions,points,nexus,names,bosses,encounters,characters,heights]=await Promise.all([
    image(host+'pywel.webp'),image(host+'pywel-thumb.webp'),json('nodes','world'),json('regions','world'),
    json('points'),json('nexus'),json('knowledge'),json('boss-points'),json('boss-encounters'),json('characters'),fetch(host+'height.bin').then(r=>r.arrayBuffer()).then(buf=>new Int16Array(buf))])
  const records=[]
  const groups=state.config.actions
  const travel=new Set(groups[21].keys)
  const dlcScenes=new Set(state.config.dlcScenes),dlcKnowledge=new Set(state.config.dlcKnowledge)
  function add(p){
    p.cat=groupToCat.get(p.group)
    if(p.cat===undefined)return
    const [x,y,z]=p.xyz
    ;[p.u,p.v]=px(x,z)
    p.dlc=!!p.dlc||dlcScenes.has(p.scene)||dlcKnowledge.has(p.key)
    p.search=[p.name,p.code,p.id,p.scene,p.key,isBoss(p)?'Boss 首领 '+(p.group===bossGroup?'复战 Rematch':p.aliases):'',categories[p.cat][0],p.dlc?'DLC':''].join(' ').toLowerCase()
    records.push(p)
  }
  const bellNames={Hernand:'埃尔南德',Pailune:'佩伦',Calphade:'卡尔佩德',Demeniss:'德梅尼斯',Delesyia:'德雷西亚',Varnia:'巴尔尼亚',Tashkalp:'塔什卡尔普',ScholastoneInstitute:'斯科拉斯敦研究院'}
  function bellName(code){
    const zone=code.split('_').pop()
    if(english())return bellNames[zone]?zone.replace('ScholastoneInstitute','Scholastone Institute')+' Bell':'Bell'
    return (bellNames[zone]||'')+'之钟'
  }
  for(const [id,[group,x,y,z,code]] of Object.entries(points)){
    const key=group===21&&travel.has(nexus[id])?nexus[id]:0
    const label=group===21?t('阿比斯痕迹','Abyss Nexus'):group===20?bellName(code):names[groups[group].keys[0]]
    add({id,scene:id,key,group,xyz:[x,y,z],code,name:label||categories[groupToCat.get(group)][0]})
  }
  const kinds={battle:t('首领战场','Battle'),ambush:t('伏击','Ambush'),stand:t('驻守','Guard post'),captain:t('据点头目','Captain')}
  for(const boss of encounterMarkers(encounters,characters,english(),kinds))add(boss)
  for(const boss of bossMarkers(bosses,names))add(boss)
  const keyGroups=new Map()
  for(const a of groups.slice(0,9))for(const key of a.keys)keyGroups.set(key,a.n)
  for(const [id,xyz] of Object.entries({...nodes,...regions})){
    const key=+id,group=keyGroups.get(key)
    if(group==null)continue
    add({id:'k'+id,scene:'',key,group,xyz,name:names[key]||placeNames[group]+' #'+id,code:placeNames[group]})
  }
  const symbols=await Promise.all([...categories,...special].map(([,symbol,color])=>{
    const svg=icon(symbol,28).replace('<svg ','<svg xmlns="http://www.w3.org/2000/svg" ').replace('currentColor',color).replace('1.75','2.1')
    return image('data:image/svg+xml;charset=UTF-8,'+encodeURIComponent(svg))
  }))
  const labels=cities.filter(key=>nodes[key]&&names[key]).map(key=>({name:names[key],dlc:dlcKnowledge.has(key),uv:px(nodes[key][0],nodes[key][2])}))
  return {map,mini,records,symbols,heights,labels}
}
export async function atlas(root){
  release()
  const dlc=state.config.dlc
  setMapExtent(dlc)
  if(source!==state.doc.file.path){source=state.doc.file.path;view=init()}
  const categories=categoryList(),special=specialList()
  const pinCat=categories.findIndex(v=>v[3].includes(-1))
  const playerCat=categories.length, destinationCat=playerCat+1, pointCat=playerCat+2
  view.active??=new Set(categories.flatMap((v,i)=>defaultGroups.has(v[3][0])?[i]:[]))
  const cacheKey=locale()+'-'+dlc
  if(baseLocale!==cacheKey){
    baseLocale=cacheKey
    base=load(categories,special)
    if(view.focus?.cat===pointCat)view.focus={...view.focus,name:special[2][0]}
  }
  const [data,save]=await Promise.all([base,api('map')])
  const fog=fogImage(save.overlay)
  const baseFog=!dlc&&!!fog
  const clear=save.fog||baseFog&&originalGrid(save.overlay,t).every(b=>b===255)
  let cover=null,studio=null
  const all=[...categories,...special]
  const taken=new Set(save.taken)
  const storage='pywel-pins:'+source
  let pins=[]
  try{pins=JSON.parse(localStorage.getItem(storage)||'[]')}catch{}
  const pos=(xyz,cat,id,name)=>{const [u,v]=px(xyz[0],xyz[2]);return {id,xyz,u,v,cat,name,key:0,group:-1,search:name.toLowerCase()}}
  const {records,repair}=markerState(data.records,save)
  const repairCount=repair.traces.length+repair.stones.length
  const target=state.siteToShow
  state.siteToShow=null
  const requested=target&&records.find(p=>typeof target==='string'?p.scene===target:p.key===target)
  if(requested){
    if(!requested.dlc)view.dlcOnly=false
    view.active.add(requested.cat)
    view.search=''
    view.filter='all'
  }else if(target)toast(t('此地点没有可用的地图标记。','This site has no map marker.'))
  // Fetch once per rendered save revision and only when a site is selected.
  let occupations
  async function siteInfo(panel,key){
    try{
      occupations??=api('strongholds').then(data=>new Map(data.rows.map(r=>[r.knowledge,r])))
      const row=(await occupations).get(key)
      if(!panel.isConnected||!row||(!row.enemy&&!row.occupied))return
      const status=row.occupied?t('敌对占领','Occupied'):t('已解放','Liberated')
      panel.innerHTML=`<span class="${row.occupied?'hostile':''}">${icon('swords',15)}${status} · ${esc(row.enemy||t('未知势力','Unknown faction'))}</span>
        ${row.events.length?`<button>${occupationLabel(row)}</button>`:`<small>${t('特殊占领状态只读','Special occupation · read-only')}</small>`}`
      const action=$('button',panel)
      if(action)action.onclick=()=>editOccupation(row)
    }catch(error){panel.textContent=error.message}
  }
  const extras=[]
  if(save.player)extras.push(pos(save.player,playerCat,'me',t('玩家位置','Player Position')))
  if(save.destination&&save.destination.some(v=>v!==0))extras.push(pos(save.destination,destinationCat,'dest',t('游戏目的地','Destination')))
  const player=extras.find(p=>p.id==='me')
  if(!view.center)view.center=player?[player.u,player.v]:[.5,.5]
  root.className='atlas'
  root.innerHTML=`<aside class="map-rail"><div class="map-hd">
    <div class="map-title"><h2>${t('地图探索','World Map')}</h2><span>${dlc?t('帕卫尔与海域','Pywel & Seas'):t('帕卫尔大陆','Pywel')}</span></div>
    <label class="map-query">${icon('search',17)}<input type="search" placeholder="${t('搜索地点、资源或编号','Search places, resources or IDs')}" value="${esc(view.search)}"></label>
    ${dlc?`<div class="map-expansion"><label title="${t('只筛选显示的标记，范围与画笔仍按覆盖位置生效。','Filters markers only. Area and brush actions still affect all covered waypoints.')}"><input type="checkbox" id="dlc-only" ${view.dlcOnly?'checked':''}>${t('仅 DLC 标记','DLC markers only')}</label><button id="ocean-view" class="ghost">${icon('waves',15)}${t('海域总览','Ocean view')}</button></div>`:''}
    <div class="map-switch">${[['all',t('全部','All')],['seen',t('已发现','Discovered')],['missing',t('未发现','Undiscovered')]].map(([k,l])=>`<button data-mode="${k}">${l}</button>`).join('')}</div></div>
    <div class="map-stats"></div><div class="map-cats"></div>
    ${repairCount?`<button id="repair-waypoints">${icon('waypoints',16)}${t('补全传送点','Complete waypoints')}<b>${repairCount}</b></button>`:''}
    <div class="map-ops"><button id="fog-edit" ${fog?'':'disabled'} title="${fog?t('使用画笔或矢量蒙版编辑迷雾','Edit fog with a brush or vector mask'):t('当前迷雾格式不支持局部编辑','This fog format does not support partial edits.')}">${icon('brush',16)}${t('迷雾编辑','Edit fog')}</button><button id="reveal" ${clear?'disabled':''}>${icon('sun',16)}${clear?t('迷雾已清除','Fog cleared'):baseFog?t('揭开本体迷雾','Clear base fog'):t('揭开全部迷雾','Clear all fog')}</button></div></aside>
    <div class="viewport">
    <canvas id="terrain" tabindex="0" aria-label="${t('帕卫尔地图，滚轮缩放，拖动平移，单击选择标记，右键添加标注','Map of Pywel. Scroll to zoom, drag to pan, click a marker to select it, or right-click to add a pin.')}"></canvas>
    <div class="map-top"><div class="map-legend">${icon('compass',18)}${t('<b>帕卫尔</b><span></span>PYWEL','<b>PYWEL</b>')}</div>
      <button id="player-tool" title="${t('查看玩家坐标并编辑位置','View and edit player coordinates')}" ${player?'':'disabled'}>${icon('navigation',17)}${t('玩家位置','Player position')}</button>
      <button id="pin-tool" title="${t('在地图上单击放置本地标注','Click the map to add a local pin')}">${icon('map-pin-plus',17)}${t('添加标注','Add pin')}</button>
    </div>
    <div class="windrose"><span>N</span><svg viewBox="0 0 70 70"><g fill="none" stroke="#f7e7bb" stroke-width="1"><circle cx="35" cy="35" r="24"/><circle cx="35" cy="35" r="21"/><path d="m13 13 44 44M13 57l44-44M3 35h64"/></g><path fill="#ffefd2" d="M35 1 28 38l7-4 7 4z"/><path fill="#ab412d" d="M35 69 28 38l7-4 7 4z"/></svg></div>
    <div class="map-bar">
      <button id="me" title="${t('定位角色','Center on player')}" ${player?'':'disabled'}>${icon('locate-fixed',19)}</button>
      <button id="fit" title="${t('查看全图','Fit entire map')}">${icon('maximize-2')}</button>
      <button id="zoomIn" title="${t('放大','Zoom in')}">${icon('plus',20)}</button>
      <output></output><button id="zoomOut" title="${t('缩小','Zoom out')}">${icon('minus',20)}</button>
    </div>
    <div class="mini"><canvas width="300" height="300" title="${t('地图缩略图 · 单击或拖动定位，滚轮缩放','Minimap · Click or drag to navigate, scroll to zoom')}"></canvas></div>
    <div class="map-bottom"><span id="scale"></span><span id="coords"></span></div>
    <div class="fog-visibility" role="group" aria-label="${t('迷雾显示模式','Fog display mode')}">
      ${icon('cloud-fog',16)}<span>${t('迷雾','Fog')}</span>${[['cover',t('覆盖','Cover')],['shadow',t('阴影','Shadow')],['off',t('不显示','Off')]].map(([id,name])=>`<button data-fog-view="${id}" ${fog?'':'disabled'}>${name}</button>`).join('')}
    </div>
    <div class="map-tip" hidden></div><div class="map-detail" hidden></div></div>`
  const el=sel=>$(sel,root)
  const canvas=el('#terrain'),ctx=canvas.getContext('2d'),mini=el('.mini canvas'),mc=mini.getContext('2d')
  const rail=el('.map-cats'),box=el('.map-detail'),tip=el('.map-tip'),search=el('.map-query input')
  let width,height,size,x0,y0,visible=[],local=[],hits=[],frame=0,over=null,choosing=false,drag=null
  let preview=null,groundTimer
  if(repairCount)el('#repair-waypoints').onclick=async()=>{
    const n=repair.traces.length,m=repair.stones.length
    const result=dialog(t('补全传送点','Complete waypoints'),`<div class="waypoint-repair">
      ${n?`<label><input type="checkbox" id="fix-traces" checked>${t('阿比斯痕迹','Abyss Nexuses')} · ${n}</label>
        <p>${t('这些痕迹已有知识，缺少有效的场景记录。补全可修复旧版的激活记录。','These Nexuses have knowledge but lack a valid scene record. Add missing records from earlier edits.')}</p>`:''}
      ${m?`<label><input type="checkbox" id="fix-stones">${t('阿比斯标石','Abyss Cressets')} · ${m}</label>
        <p>${t('这些标石已发现但尚未激活，可能包括正常游玩中未解开的谜题。勾选后会完成其关联挑战。','These Cressets have been discovered but are inactive. They may include unsolved puzzles from normal play. Selecting them completes their linked challenges.')}</p>`:''}
      <p>${t('作用于当前模式的整张地图，包括隐藏点位。不改变迷雾。','Covers the entire current map, including hidden markers. Fog stays unchanged.')}</p></div>`,
      [['',t('取消','Cancel')],['apply',t('补全所选','Apply selection'),'primary']],'waypoints')
    const traceBox=$('#fix-traces'),stoneBox=$('#fix-stones')
    const sync=()=>{$('#modal [data-close="apply"]').disabled=!traceBox?.checked&&!stoneBox?.checked}
    for(const b of [traceBox,stoneBox])if(b)b.onchange=sync
    sync()
    if(await result!=='apply')return
    const traces=traceBox?.checked?repair.traces:[],stones=stoneBox?.checked?repair.stones:[]
    if(traces.length+stones.length)await change('repairWaypoints',{traces,stones},t('补全传送点','Complete waypoints')+' · '+(traces.length+stones.length))
  }
  const selected=()=>view.focus
  const allPoints=()=>view.dlcOnly?records.filter(p=>p.dlc):records.concat(local)
  const matches=p=>view.filter==='all'||p.group===-1||p.group!==encounterGroup&&(view.filter==='seen')===p.done
  function statusOf(p){
    if(isWaypoint(p))return p.done?t('已激活','Active'):p.partial?
      p.group===21?t('缺少场景记录','Scene record missing'):t('已发现，未激活','Discovered, inactive'):t('未激活','Inactive')
    if(p.group===encounterGroup)return p.subtype
    if(p.group===bossGroup)return p.done?t('已习得知识','Knowledge learned'):t('未习得知识','Knowledge unknown')
    return taken.has(p.id)?t('已完成','Completed'):p.done?t('已发现','Discovered'):t('未发现','Undiscovered')
  }
  function updateList(){
    local=pins.map(p=>pos(p.xyz,pinCat,p.id,p.name)).filter(p=>p.u>=0&&p.u<1&&p.v>=0&&p.v<1)
    const total=allPoints()
    const counts=categories.map(()=>[0,0])
    for(const p of total){counts[p.cat][1]++;if(p.done)counts[p.cat][0]++}
    const q=view.search.toLowerCase().trim()
    for(const b of root.querySelectorAll('[data-mode]'))b.classList.toggle('active',b.dataset.mode===view.filter)
    visible=total.filter(p=>matches(p)&&(q?p.search.includes(q):view.active.has(p.cat)))
    const stats=el('.map-stats')
    if(q){
      stats.innerHTML=`<span>${t(`匹配 ${n(visible.length)} 个标记`,`Matches · ${n(visible.length)}`)}</span><button class="ghost">${t('清除搜索','Clear search')}</button>`
      $('button',stats).onclick=()=>{search.value=view.search='';updateList();redraw()}
      rail.innerHTML=visible.slice(0,150).map(p=>`<button class="map-result">${icon(all[p.cat][1],17)}<div>${esc(p.name)}<small>${isBoss(p)?esc(p.subtype||t('复战','Rematch'))+' · ':''}${Math.round(p.xyz[0])}, ${Math.round(p.xyz[2])}</small></div>${p.done?icon('circle-check',15):''}</button>`).join('')+(visible.length>150?t('<p>请缩小搜索范围以查看更多结果</p>','<p>Narrow your search for more results.</p>'):visible.length===0?t('<p>没有符合条件的标记</p>','<p>No matching markers.</p>'):'')
      rail.querySelectorAll('button').forEach((b,i)=>b.onclick=()=>focus(visible[i]))
    }else{
      stats.innerHTML=`<span>${t('标记图层','Marker layers')}</span><button class="ghost">${view.active.size===categories.length?t('全部隐藏','Hide all'):t('全部显示','Show all')}</button>`
      $('button',stats).onclick=()=>{view.active=view.active.size===categories.length?new Set():new Set(categories.keys());updateList();redraw()}
      rail.innerHTML=categories.map(([label,sym,color],i)=>`<button class="map-cat ${view.active.has(i)?'active':''}" aria-pressed="${view.active.has(i)}" style="--cat:${color}" title="${label} · ${n(counts[i][1])} ${t('个标记','markers')}"><span class="cat-ic">${icon(sym,18)}</span><span>${label}</span><small>${i===pinCat||categories[i][3][0]===encounterGroup?counts[i][1]:n(counts[i][0])+' / '+n(counts[i][1])}</small><i>${icon('check',12)}</i></button>`).join('')
      rail.querySelectorAll('button').forEach((b,i)=>{
        b.hidden=view.dlcOnly&&!counts[i][1]
        b.onclick=()=>{if(view.active.has(i))view.active.delete(i);else view.active.add(i);updateList();redraw()}
      })
    }
    updateFog()
  }
  function updateFog(){
    for(const b of root.querySelectorAll('[data-fog-view]'))b.setAttribute('aria-pressed',String(b.dataset.fogView===view.fogMode))
  }
  const geometry=()=>({x0,y0,width,height,scale:size/WORLD,center:[...view.center],zoom:view.zoom})
  function refreshGeometry(){
    const r=canvas.getBoundingClientRect(),dpr=window.devicePixelRatio||1
    width=r.width;height=r.height
    canvas.width=Math.round(width*dpr);canvas.height=Math.round(height*dpr)
    ctx.setTransform(dpr,0,0,dpr,0,0)
    redraw()
  }
  function redraw(){if(!frame)frame=requestAnimationFrame(draw)}
  function draw(){
    frame=0
    if(!root.isConnected||!width||!height)return
    size=Math.min(width,height)*view.zoom
    for(const [i,w] of [[0,width],[1,height]]){
      const half=Math.min(.5,w/(2*size));view.center[i]=clamp(view.center[i],half,1-half)
    }
    x0=width/2-view.center[0]*size;y0=height/2-view.center[1]*size
    ctx.clearRect(0,0,width,height)
    ctx.drawImage(data.map,x0,y0,size,size)
    const showingDraft=studio?.drawFog(ctx,geometry(),view.fogMode)
    if(!showingDraft&&fog&&view.fogMode!=='off'){
      ctx.save()
      if(view.fogMode==='cover'){
        cover??=fogImage(save.overlay,true)
        ctx.imageSmoothingEnabled=false
        ctx.drawImage(cover,11.4,11.6,SIDE,SIDE,x0,y0,size,size)
      }else{ctx.globalAlpha=.69;ctx.drawImage(fog,x0,y0,size,size)}
      ctx.restore()
    }
    ctx.textAlign='center';ctx.textBaseline='middle'
    const selection=selected()
    if(selection){
      const x=x0+selection.u*size,y=y0+selection.v*size,r=view.radius*size/WORLD
      ctx.save();ctx.beginPath();ctx.arc(x,y,r,0,Math.PI*2);ctx.setLineDash([5,5]);ctx.lineWidth=1.3;ctx.strokeStyle='#f5dab0';ctx.stroke();ctx.fillStyle='#ffcc7822';ctx.fill();ctx.restore()
    }
    hits=[]
    const grid=new Map(),spacing=view.zoom>10?26:33
    for(const point of visible){
      if(point.id===selection?.id)continue
      const x=x0+point.u*size,y=y0+point.v*size
      if(x<0||y<0||x>width||y>height)continue
      const key=Math.floor(x/spacing)+Math.floor(y/spacing)*10000
      let cluster
      for(const delta of [0,1,-1,10000,-10000,10001,-10001,9999,-9999]){
        const near=grid.get(key+delta)
        if(near&&(near.x-x)**2+(near.y-y)**2<spacing*spacing){cluster=near;break}
      }
      if(cluster)cluster.members.push(point)
      else{const hit={x,y,members:[point]};grid.set(key,hit);hits.push(hit)}
    }
    for(const p of extras)if(p.id!==selection?.id)hits.push({x:x0+p.u*size,y:y0+p.v*size,members:[p]})
    if(selection)hits.push({x:x0+selection.u*size,y:y0+selection.v*size,members:[selection]})
    paintLabels()
    for(const hit of hits)paintMark(hit)
    studio?.drawTools(ctx,geometry())
    el('.map-bar output').textContent=Number(view.zoom.toFixed(1))+'×'
    const meters=[2000,1000,500,250,100,50,25].find(v=>v*size/WORLD<=120)||25
    el('#scale').style.width=meters*size/WORLD+'px'
    el('#scale').textContent=meters>=1000?meters/1000+' km':meters+' m'
    const k=mini.width
    mc.drawImage(data.mini,0,0,k,k)
    const x=-x0/size*k,y=-y0/size*k,w=width/size*k,h=height/size*k
    mc.beginPath();mc.rect(0,0,k,k);mc.rect(x,y,w,h);mc.fillStyle='#07101699';mc.fill('evenodd')
    mc.strokeStyle='#ffe1a1';mc.lineWidth=3;mc.strokeRect(x,y,w,h)
    if(player){mc.fillStyle='#fff';mc.beginPath();mc.arc(player.u*k,player.v*k,5,0,7);mc.fill()}
    if(preview){
      const [u,v]=preview
      ctx.save()
      ctx.translate(x0+u*size,y0+v*size)
      ctx.beginPath();ctx.arc(0,0,12,0,Math.PI*2)
      for(let i=0;i<4;i++){ctx.moveTo(0,7);ctx.lineTo(0,19);ctx.rotate(Math.PI/2)}
      ctx.strokeStyle='#162127';ctx.lineWidth=5;ctx.stroke()
      ctx.strokeStyle='#ffe59a';ctx.lineWidth=2;ctx.stroke()
      ctx.restore()
      mc.strokeStyle='#ffe59a';mc.lineWidth=3;mc.beginPath();mc.arc(u*k,v*k,7,0,Math.PI*2);mc.stroke()
    }
  }
  function paintLabels(){
    ctx.save()
    ctx.font=(view.zoom>2?'bold 17px ':'bold 13px ')+t('"SimSun",serif','Georgia,serif')
    ctx.letterSpacing=t('2px','0.5px');ctx.strokeStyle='#142220b0';ctx.lineWidth=3;ctx.lineJoin='round'
    ctx.shadowColor='#000';ctx.shadowBlur=4;ctx.fillStyle='#fff2ce'
    const placed=[]
    for(const {uv:[u,v],name,dlc} of data.labels){
      if(view.dlcOnly&&!dlc)continue
      const cx=x0+u*size,cy=y0+v*size
      if(cx<0||cy<0||cx>width||cy>height)continue
      const half=ctx.measureText(name).width/2+3
      for(const [dx,dy] of [[0,-32],[0,35],[half+25,0],[-half-25,0],[0,-57],[0,62],[half+12,-35],[-half-12,-35]]){
        const x=cx+dx,y=cy+dy
        if(x-half<0||x+half>width||y<15||y>height-15)continue
        if(y<73&&x-half<465||y>height-195&&x+half>width-195||y<112&&x+half>width-110)continue
        if(hits.some(h=>Math.abs(h.x-x)<half+16&&Math.abs(h.y-y)<29))continue
        if(placed.some(b=>Math.abs(b.x-x)<half+b.half+12&&Math.abs(b.y-y)<32))continue
        ctx.strokeText(name,x,y);ctx.fillText(name,x,y);placed.push({x,y,half});break
      }
    }
    ctx.restore()
  }
  function paintMark(hit){
    const {x,y,members}=hit,p=members[0],isChosen=p.id===selected()?.id
    const hot=isChosen||p.id===over
    const count=members.length
    const color=all[p.cat][2]
    const r=hot?18:p.cat>=playerCat?16:count>1?15:13
    ctx.save();ctx.translate(x,y)
    ctx.shadowColor='#030608af';ctx.shadowBlur=6;ctx.shadowOffsetY=2
    if(hot){ctx.beginPath();ctx.arc(0,0,r+4,0,7);ctx.strokeStyle='#fff3c6';ctx.lineWidth=1.5;ctx.stroke()}
    ctx.beginPath();ctx.arc(0,0,r,0,7)
    ctx.fillStyle=p.id==='me'?'#a3382a':hot?'#312e25':'#141e22f2';ctx.fill()
    ctx.shadowColor='transparent';ctx.lineWidth=p.cat>=playerCat?2:1.5;ctx.strokeStyle=color;ctx.stroke()
    if(count>1){
      ctx.font='bold 12px Segoe UI';ctx.fillStyle='#fff3d0';ctx.fillText(count,0,0)
    }else{
      const s=r*1.24;ctx.drawImage(data.symbols[p.cat],-s/2,-s/2,s,s)
    }
    if(p.done&&count===1){
      ctx.fillStyle='#8ce1ba';ctx.beginPath();ctx.arc(r*.74,r*.72,5.6,0,7);ctx.fill()
      ctx.strokeStyle='#192820';ctx.lineWidth=1.6;ctx.beginPath();ctx.moveTo(r*.74-3,r*.72);ctx.lineTo(r*.74-1,r*.72+2);ctx.lineTo(r*.74+3,r*.72-2);ctx.stroke()
    }
    ctx.restore()
  }
  function moveTo(u,v,level){view.zoom=clamp(level,1,56);view.center=[u,v];redraw()}
  function focus(p){
    moveTo(p.u-.13*width/(Math.min(width,height)*Math.max(6,view.zoom)),p.v,Math.max(6,view.zoom))
    detail(p)
  }
  function localPoint(x,y){
    const u=(x-x0)/size,v=(y-y0)/size
    if(u<0||v<0||u>=1||v>=1)return null
    const h=data.heights[Math.floor(v*1024)*1024+Math.floor(u*1024)]
    const p=pos([u*WORLD+WEST,h===-32768?null:h,NORTH-v*WORLD],pointCat,'point',t('地图选点','Selected Point'))
    return p
  }
  function hitAt(x,y){return hits.findLast(h=>(x-h.x)**2+(y-h.y)**2<=17**2)}
  function close(){clearTimeout(groundTimer);preview=null;view.focus=null;box.hidden=true;redraw()}
  function detail(p){
    clearTimeout(groundTimer);preview=null;box.scrollTop=0
    view.focus=p;box.hidden=false;tip.hidden=true
    if(size&&x0+p.u*size<364&&y0+p.v*size>60){
      const z=Math.max(view.zoom,1.2*width/Math.min(width,height))
      moveTo(p.u-.16*width/(Math.min(width,height)*z),p.v,z)
    }
    const [label,symbol,color]=all[p.cat]
    const [x,y,z]=p.xyz
    const travel=p.group===21,unknown=travel&&!p.key,plain=p.group===-1,boss=isBoss(p)
    const status=statusOf(p)
    const subtitle=plain?(p.cat===pinCat?t('仅保存在本机','Saved locally'):p.cat===playerCat?t('当前存档 · 玩家坐标','Current save · Player coordinates'):t('世界坐标','World coordinates')):label+' · '+status+(p.dlc?' · DLC':'')
    const canForget=isWaypoint(p)||p.key||!taken.has(p.id)
    const activeLabel=travel?t('激活阿比斯痕迹','Activate Nexus'):p.group===22?t('激活标石并完成挑战','Activate Cresset and complete challenge'):p.key?t('习得地点知识','Learn location knowledge'):t('标记为已发现','Mark as discovered')
    box.innerHTML=`<div class="point-head" style="--poi:${color}"><span>${icon(symbol,22)}</span><div><h3>${esc(p.name)}</h3><small>${subtitle}</small></div><button class="ghost close-detail">${icon('x',16)}</button></div>
    ${!plain?`<p title="${esc(p.id)}">${esc(p.key?t('知识 #','Knowledge #')+p.key:p.code)}</p>`:''}
    <div class="xyz">${['X','Y','Z'].map((axis,i)=>`<label>${axis}<input type="number" step="any" aria-label="${axis} ${t('坐标','coordinate')}" value="${p.xyz[i]==null?'':Number(p.xyz[i].toFixed(3))}"></label>`).join('')}</div>
    <div class="ground-line"><label><input type="checkbox" checked id="snap-y">${t('自动贴地','Snap to ground')}</label>
      <button class="ghost" id="preview-point">${icon('crosshair',15)}${t('预览位置','Preview position')}</button></div>
    <p class="ground-hint" role="status"></p>
    <button id="move-player" class="primary" disabled>${icon('navigation',16)}${p.cat===playerCat?t('应用玩家位置','Apply position'):t('设为玩家位置','Move player here')}</button>
    ${save.canMovePlayer?'':t('<p>仅支持编辑帕卫尔主世界的玩家位置。</p>','<p>You can move the player only in the open world of Pywel.</p>')}
    ${p.group===encounterGroup?`<p>${t('此处为战斗场景的参考位置。首领是否出现取决于任务和世界状态。','This marker locates a combat scene. The boss may only appear during specific quests or world states.')}<br>${t('出场角色','Actor')} #${p.actor}</p>`:boss?`<p>${t("标记为首领复战地点，勾号表示已习得对应知识。首领实时位置和战斗状态不在此显示。","Rematch location. A check means you have the associated knowledge. Live positions and combat state are unavailable.")}</p>`:!plain?unknown?t('<p>未匹配传送知识，仅供定位。</p>','<p>No matching fast travel knowledge. Use this marker for navigation only.</p>'):!p.done||canForget?`<button id="discover" class="${!p.done?'primary':''}">${icon(p.done?'eye-off':'map-pin-check',16)}${p.done?isWaypoint(p)?t('禁用传送点','Disable waypoint'):(p.key?t('遗忘地点知识','Forget location knowledge'):t('移除发现记录','Remove discovery')):activeLabel}</button>`:'':''}
    ${p.group===18?t('<p>发现图标不会领取宝箱奖励。</p>','<p>Discovering a chest does not collect its rewards.</p>'):travel&&!unknown?t('<p>同时更新传送知识和场景发现记录。</p>','<p>Updates both fast travel knowledge and the scene record.</p>'):''}
    <div class="two"><button id="destination" title="${t('设置游戏内导航目标','Set the in-game navigation target')}">${icon('flag',15)}${t('设为目的地','Set destination')}</button>
    <button id="note">${icon(p.cat===pinCat?'trash-2':'pin',15)}${p.cat===pinCat?t('移除标注','Remove pin'):t('本地标注','Add pin')}</button></div>
    <div class="fog-zone"><label>${t('范围模式','Area controls')}<select id="radius">${[50,100,250,500].map(r=>`<option value="${r}" ${view.radius===r?'selected':''}>${t('半径','Radius')} ${r} m</option>`).join('')}</select></label>
    ${fog?`<div class="two"><button id="clearFog">${icon('sun',15)}${t('揭开迷雾','Clear fog')}</button><button id="addFog">${icon('cloud-fog',15)}${t('恢复迷雾','Restore fog')}</button></div>`:''}
    <div class="range-travel"><div>${t('范围内的传送点','Waypoints in range')}</div>
      <label><input type="checkbox" id="range-traces" ${view.traces?'checked':''}>${t('阿比斯痕迹','Abyss Nexuses')}<small></small></label>
      <label><input type="checkbox" id="range-stones" ${view.stones?'checked':''}>${t('阿比斯标石','Abyss Cressets')}<small></small></label>
      <div class="two">${[['enable',t('启用','Enable')],['disable',t('禁用','Disable')],['invert',t('反向','Invert')]].map(([a,label])=>`<button data-travel="${a}">${label}</button>`).join('')}</div>
      <p id="travel-hint"></p></div></div>`
    $('.close-detail',box).onclick=close
    // Some strongholds use a spire, sanctuary or region icon on the map.
    if(p.key&&p.group>=0&&p.group<=8){
      const panel=document.createElement('div')
      panel.className='map-occupation'
      $('.point-head',box).after(panel)
      siteInfo(panel,p.key)
    }
    if(el('#discover'))el('#discover').onclick=async()=>{
      if(isWaypoint(p)){
        const label=p.done?t('禁用传送点','Disable waypoint'):activeLabel
        const warning=travel?t('同时清除传送知识和场景发现记录。','Remove both fast travel knowledge and scene discovery.'):
          p.done?t('移除场景发现记录，保留已完成的挑战。','Remove the discovery record and preserve completed challenges.'):
          t('同时完成标石对应的挑战，可能影响任务进度。','This completes the linked Cresset challenge and may affect quest progress.')
        if((p.done||!travel)&&!await confirmBox(label,warning,t('继续','Continue')))return
        return change('waypoint',{group:p.group,scene:p.scene,key:p.key,action:p.done?'disable':'enable'},label+' · '+p.name)
      }
      if(p.done){
        if(!await confirmBox(t('移除探索记录','Remove discovery'),p.name+t(' 的'+(p.key?'知识和学习来源将被清除。':'发现记录会被移除。')+'已经触发的任务和奖励不会自动回退。',
          (p.key?' will lose its knowledge and learning sources.':' will be marked undiscovered.')+' This will not undo triggered quests or rewards.'),t('移除','Remove')))return
        await change(p.key?'forgetMap':'unmark',p.key?{key:p.key}:{scene:p.scene},t('移除探索 · ','Remove discovery · ')+p.name)
      }else{
        await change('marker',{group:p.group,key:p.key,scene:p.scene},activeLabel+' · '+p.name)
      }
    }
    const fields=[...box.querySelectorAll('.xyz input')]
    const [east,alt,north]=fields,snap=el('#snap-y'),move=el('#move-player'),hint=el('.ground-hint')
    const dest=el('#destination'),note=el('#note'),locate=el('#preview-point')
    const horizontal=()=>({x:east.valueAsNumber,z:north.valueAsNumber})
    const fmt=n=>String(Number(n.toFixed(3)))
    const original=[east.value,north.value]
    let request=0,relief=0,keepSaved=false
    function getCoords(){
      const xyz=fields.map(i=>i.valueAsNumber)
      if(!xyz.every(Number.isFinite))throw Error(t('请补全 X、Y、Z 坐标，水面等区域无法估算高度。','Enter all three coordinates. Height cannot be estimated in areas such as open water.'))
      return xyz
    }
    function statusLine(message,warning=false){
      hint.textContent=message
      hint.classList.toggle('warning',warning)
      const ready=fields.every(i=>Number.isFinite(i.valueAsNumber))
      dest.disabled=!ready
      note.disabled=p.cat!==pinCat&&!ready
      move.disabled=!save.canMovePlayer||!snap.checked||!ready||keepSaved
    }
    function sample(delay=0){
      const seq=++request,{x,z}=horizontal()
      clearTimeout(groundTimer)
      const edited=east.value!==original[0]||north.value!==original[1]
      const inside=x>=WEST&&x<WEST+WORLD&&z<=NORTH&&z>NORTH-WORLD
      locate.disabled=!inside
      preview=edited&&inside?px(x,z):null
      redraw()
      alt.readOnly=snap.checked
      keepSaved=p.cat===playerCat&&!edited
      if(!snap.checked){
        statusLine(t('手动 Y 仅用于导航和标注。移动玩家需开启自动贴地。','Manual Y is for navigation and pins only. Enable ground snapping to move the player.'))
        return
      }
      if(keepSaved){
        alt.value=fmt(p.xyz[1])
        statusLine(t('当前为存档原坐标，修改 X 或 Z 后自动计算地面 Y。','Showing the saved position. Change X or Z to calculate ground height.'))
        return
      }
      alt.value=''
      if(!inside)return statusLine(Number.isFinite(x)&&Number.isFinite(z)?t('坐标超出地表范围，请重新选点。','Outside the terrain map. Pick another spot.'):t('请输入有效的 X、Z 坐标。','Enter valid X and Z coordinates.'),true)
      statusLine(t('正在读取地形高度…','Reading terrain height…'))
      groundTimer=setTimeout(async()=>{
        try{
          const result=await api('ground',{x,z})
          if(seq!==request||!alt.isConnected)return
          alt.value=fmt(result.y)
          relief=result.relief
          const difference=p.cat!==pointCat&&!edited&&y!=null&&Math.abs(y-result.y)>3
          if(relief>2)statusLine(t(`附近地形高差 ${relief.toFixed(1)} 米，建议另选平地。`,`The ground varies by ${relief.toFixed(1)} m nearby. Choose a flatter spot.`),true)
          else if(difference)statusLine(t(`标记原始 Y 为 ${fmt(y)}，落点已调整到地表。`,`Snapped to ground level. The original marker height was Y = ${fmt(y)}.`),true)
          else statusLine(t('Y 已贴合地表，不含桥面、建筑楼层或洞穴。','Y is set to ground level. Bridges, floors and caves are excluded.'))
        }catch(e){
          if(seq===request&&alt.isConnected)statusLine(e.message,true)
        }
      },delay)
    }
    east.oninput=north.oninput=()=>sample(120)
    alt.oninput=()=>sample()
    snap.onchange=()=>{
      if(!snap.checked&&east.value===original[0]&&north.value===original[1])alt.value=y==null?'':fmt(y)
      sample()
    }
    locate.onclick=()=>{
      const {x,z}=horizontal(),[u,v]=px(x,z),zoom=Math.max(9,view.zoom)
      moveTo(u-.16*width/(Math.min(width,height)*zoom),v,zoom)
    }
    move.onclick=async()=>{
      const {x,z}=horizontal(),target=getCoords()
      const values=xyz=>xyz.map(fmt).join('  /  ')
      const caution=relief>2?t(`附近高差约 ${relief.toFixed(1)} 米，落点可能位于陡坡，建议选择平坦地面。`,`The ground varies by about ${relief.toFixed(1)} m nearby. You may land on a steep slope. Choose a flatter spot.`):t('地形高度不包含桥面、室内楼层、洞穴或空中平台。','Terrain height excludes bridges, indoor floors, caves and floating platforms.')
      if(!await confirmBox(t('修改玩家位置','Move player'),`${t('当前','Current')} X / Y / Z\n${values(player.xyz)}\n\n${t('落点','Target')} X / Y / Z\n${values(target)}\n\n${caution} ${t('此操作仅暂存坐标，写入并读档后生效。','The new position takes effect after you write the save and load it in the game.')}`,t('暂存位置','Stage position')))return
      view.focus=player
      await change('player',{x,z},`${t('玩家位置','Player position')} · X ${fmt(x)}  Y ${fmt(target[1])}  Z ${fmt(z)}`)
    }
    dest.onclick=()=>change('destination',snap.checked&&!keepSaved?horizontal():{xyz:getCoords()},t('设置目的地 · ','Set destination · ')+p.name)
    sample()
    note.onclick=async()=>{
      if(p.cat===pinCat){
        pins=pins.filter(m=>m.id!==p.id)
        localStorage.setItem(storage,JSON.stringify(pins));updateList();close()
      }else await addPin({...p,xyz:getCoords()})
    }
    const nearby=records.filter(isWaypoint)
    const insideRange=()=>nearby.filter(r=>(r.xyz[0]-x)**2+(r.xyz[2]-z)**2<=view.radius**2)
    function syncRange(){
      const covered=insideRange()
      const relevant=covered.filter(r=>r.group===21?view.traces&&r.key:view.stones)
      for(const [key,group] of [['traces',21],['stones',22]]){
        const rows=covered.filter(r=>r.group===group&&(group===22||r.key))
        $('small',el('#range-'+key).parentElement).textContent=rows.filter(r=>r.done).length+' / '+rows.length+t(' 已启用',' enabled')
      }
      const skipped=covered.filter(r=>r.group===21&&!r.key).length
      el('#travel-hint').textContent=t('包含范围内隐藏的点位，不改变迷雾。','All covered waypoints count, including hidden markers. Fog is unaffected.')+(skipped&&view.traces?t(`跳过 ${skipped} 处未匹配的痕迹。`,` Skipped ${skipped} unmatched Nexus markers.`):'')+(view.stones?t('启用标石将完成对应挑战，禁用会保留挑战进度。',' Enabling Cressets completes their challenges. Disabling keeps challenge progress.'):'')
      for(const b of box.querySelectorAll('[data-travel]')){
        const action=b.dataset.travel
        const affected=relevant.filter(r=>action==='invert'||r.done===(action==='disable'))
        b.disabled=!affected.length
        b.onclick=async()=>{
          const up=affected.filter(r=>!r.done).length,down=affected.length-up
          const kinds=[view.traces?t('阿比斯痕迹','Abyss Nexuses'):'',view.stones?t('阿比斯标石','Abyss Cressets'):''].filter(Boolean).join(t('、',', '))
          const label=`${b.textContent}${t('',' ')}${kinds} · ${view.radius} m`
          if(!await confirmBox(label,t(`启用 ${up} 处，禁用 ${down} 处。迷雾保持不变。`,`Enable ${up} and disable ${down} waypoints. Fog stays unchanged.`)+(affected.some(r=>r.group===22&&!r.done)?t('启用标石会完成关联挑战。',' Enabling Cressets completes their linked challenges.'):''),t('确认应用','Apply')))return
          await change('rangeTravel',{x,z,radius:view.radius,traces:view.traces,stones:view.stones,action},label)
        }
      }
    }
    el('#radius').onchange=e=>{view.radius=+e.target.value;syncRange();redraw()}
    for(const kind of ['traces','stones'])el('#range-'+kind).onchange=e=>{view[kind]=e.target.checked;syncRange()}
    syncRange()
    if(fog){
      const paint=reveal=>change('paint',{x,z,radius:view.radius,reveal},(reveal?t('揭开迷雾','Clear fog'):t('恢复迷雾','Restore fog'))+' · '+view.radius+' m')
      el('#clearFog').onclick=()=>paint(true)
      el('#addFog').onclick=()=>paint(false)
    }
    redraw()
  }
  async function addPin(p){
    const title=p.cat===pointCat?t('标注 ','Pin ')+(pins.length+1):p.name
    const answer=dialog(t('添加标注','Add pin'),`<p>${t('本地标注仅在编辑器中显示，按存档槽分别保存。','Pins are visible only in this editor. Each save slot has its own pins.')}</p><input maxlength="40" class="field" placeholder="${t('标注名称','Pin name')}" value="${esc(title)}">`,[['',t('取消','Cancel')],['add',t('添加','Add'),'primary']],'pin')
    $('#modal .field').select()
    if(await answer!=='add')return
    const name=$('#modal .field').value.trim()
    if(!name)return toast(t('请输入标注名称','Enter a pin name.'))
    pins.push({id:crypto.randomUUID(),name,xyz:p.xyz})
    localStorage.setItem(storage,JSON.stringify(pins))
    view.active.add(pinCat);view.search=search.value=''
    updateList();detail(local.at(-1))
  }
  function choose(value){
    choosing=value;el('#pin-tool').classList.toggle('active',value)
    canvas.classList.toggle('placing',value)
    if(value)toast(t('单击地图添加本地标注，按 Esc 取消','Click the map to place a pin. Press Esc to cancel.'))
  }
  function selectAt(x,y,mark){
    const p=localPoint(x,y)
    if(!p)return
    if(mark||choosing){choose(false);addPin(p);return}
    const hit=hitAt(x,y)
    if(!hit){detail(p);return}
    if(hit.members.length===1){detail(hit.members[0]);return}
    if(view.zoom<55){
      const avg=axis=>hit.members.reduce((sum,v)=>sum+v[axis],0)/hit.members.length
      moveTo(avg('u'),avg('v'),view.zoom*2);box.hidden=true;view.focus=null;tip.hidden=true
    }else{
      close();box.hidden=false
      box.innerHTML=`<div class="point-head"><h3>${t('附近标记','Nearby markers')}</h3><button class="ghost close-detail">${icon('x')}</button></div>`+hit.members.map(p=>`<button class="map-result">${icon(all[p.cat][1],16)}${esc(p.name)}${isBoss(p)?' · '+esc(p.subtype||t('复战','Rematch')):''} · Y ${Math.round(p.xyz[1])}</button>`).join('')
      $('.close-detail',box).onclick=close
      box.querySelectorAll('.map-result').forEach((b,i)=>b.onclick=()=>detail(hit.members[i]))
    }
  }
  canvas.onpointerdown=e=>{
    if(e.button!==0)return
    canvas.setPointerCapture(e.pointerId);drag={x:e.offsetX,y:e.offsetY,center:[...view.center],moved:false}
    tip.hidden=true
  }
  canvas.onpointermove=e=>{
    const x=e.offsetX,y=e.offsetY
    const p=localPoint(x,y)
    el('#coords').textContent=p?'X  '+Math.round(p.xyz[0])+'     Z  '+Math.round(p.xyz[2]):''
    if(drag){
      const dx=x-drag.x,dy=y-drag.y
      if(Math.hypot(dx,dy)>4)drag.moved=true
      if(drag.moved){canvas.classList.add('dragging');moveTo(drag.center[0]-dx/size,drag.center[1]-dy/size,view.zoom)}
      return
    }
    const h=hitAt(x,y),hit=h?.members[0]
    canvas.classList.toggle('hovering',!!hit)
    if(hit?.id!==over){over=hit?.id;redraw()}
    tip.hidden=!hit
    if(hit){
      tip.textContent=h.members.length>1?h.members.length+t(' 个标记 · 点击展开',' markers · Click to expand'):hit.name+(hit.group!==-1?' · '+statusOf(hit):'')
      tip.style.left=clamp(x+18,8,width-tip.offsetWidth-8)+'px'
      tip.style.top=clamp(y-36,8,height-tip.offsetHeight-8)+'px'
    }
  }
  canvas.onpointerleave=()=>{tip.hidden=true;over=null;redraw()}
  canvas.onpointerup=e=>{
    if(!drag)return
    canvas.classList.remove('dragging')
    if(!drag.moved)selectAt(e.offsetX,e.offsetY,false)
    drag=null
  }
  canvas.onpointercancel=()=>{drag=null;canvas.classList.remove('dragging')}
  canvas.oncontextmenu=e=>{e.preventDefault();selectAt(e.offsetX,e.offsetY,true)}
  canvas.onwheel=e=>{
    e.preventDefault();tip.hidden=true
    const zoom=clamp(view.zoom*Math.exp(-e.deltaY*.00165),1,56)
    const scale=1/size-1/(Math.min(width,height)*zoom)
    moveTo(view.center[0]+(e.offsetX-width/2)*scale,view.center[1]+(e.offsetY-height/2)*scale,zoom)
  }
  function miniPan(e){moveTo(e.offsetX/mini.clientWidth,e.offsetY/mini.clientHeight,view.zoom)}
  mini.onpointerdown=e=>{mini.setPointerCapture(e.pointerId);miniPan(e)}
  mini.onpointermove=e=>{if(mini.hasPointerCapture(e.pointerId))miniPan(e)}
  mini.onwheel=e=>{e.preventDefault();moveTo(e.offsetX/mini.clientWidth,e.offsetY/mini.clientHeight,view.zoom*Math.exp(-e.deltaY*.00165))}
  el('#me').onclick=()=>{close();moveTo(player.u,player.v,Math.max(view.zoom,5))}
  el('#player-tool').onclick=()=>{choose(false);focus(player);el('.xyz input').select()}
  el('#fit').onclick=()=>{close();moveTo(.5,.5,1)}
  if(dlc){
    el('#dlc-only').onchange=e=>{view.dlcOnly=e.target.checked;close();updateList();redraw()}
    el('#ocean-view').onclick=()=>{
      close()
      view.active.add(categories.findIndex(v=>v[3].includes(1)))
      view.search=search.value=''
      updateList()
      moveTo(...px(-4400,-11100),Math.min(1.85,1.08*width/Math.min(width,height)))
    }
  }
  el('#zoomIn').onclick=()=>moveTo(...view.center,view.zoom*1.4)
  el('#zoomOut').onclick=()=>moveTo(...view.center,view.zoom/1.4)
  el('#pin-tool').onclick=()=>choose(!choosing)
  for(const b of root.querySelectorAll('[data-fog-view]'))b.onclick=()=>{view.fogMode=b.dataset.fogView;updateFog();redraw()}
  el('#fog-edit').onclick=()=>{
    if(studio||!fog)return
    close();choose(false);tip.hidden=true;over=null
    studio=openFogStudio({root,canvas,records,save,geometry,redraw,moveTo,onClose:()=>{studio=null;refreshGeometry()}})
    refreshGeometry()
  }
  el('#reveal').onclick=async()=>{
    const title=el('#reveal').textContent
    const scope=baseFog?t('仅揭开本体地图范围，保留范围外的迷雾。','Clear fog inside the base map only. Fog beyond its boundaries will be preserved.'):
      t('将揭开存档中的整个共用迷雾网格，包括 DLC 海域。','Clear the entire shared fog grid in this save, including the DLC seas.')
    if(!await confirmBox(title,scope+t('地点、宝箱和传送点的发现记录会保持原样。',' Location, chest and waypoint discoveries will stay unchanged.'),t('揭开','Clear')))return
    if(baseFog)await change('fogEdit',{mask:await packFog(blank().fill(255)),mode:'remove',travel:[]},title)
    else await change('reveal',{},title)
  }
  root.querySelectorAll('[data-mode]').forEach(b=>b.onclick=()=>{view.filter=b.dataset.mode;updateList();redraw()})
  search.oninput=()=>{view.search=search.value;updateList();redraw()}
  updateList()
  rail.scrollTop=view.scroll
  rail.onscroll=()=>{if(root.isConnected)view.scroll=rail.scrollTop}
  refreshGeometry()
  if(requested)focus(requested)
  else if(view.focus){
    const p=[...allPoints(),...extras].find(v=>v.id===view.focus.id)
    if(p?.id==='me')focus(p)
    else if(p||view.focus.cat===pointCat)detail(p||view.focus);else close()
  }
  const onKey=e=>{if(!studio&&root.isConnected&&!$('#modal').open&&e.key==='Escape'){close();choose(false)}}
  document.addEventListener('keydown',onKey)
  const observer=new ResizeObserver(refreshGeometry)
  observer.observe(canvas)
  release=()=>{studio?.dispose();clearTimeout(groundTimer);observer.disconnect();document.removeEventListener('keydown',onKey);cancelAnimationFrame(frame)}
}
