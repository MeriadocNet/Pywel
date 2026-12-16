import { $, esc, icon, api, json, change, dialog, confirmBox, state, toast } from './app.js'
import { fogImage } from './fog.js'
import { openFogStudio } from './fog-studio.js'
import { placeNames } from './records.js'

const host='https://world.pywel.local/'
const categories=[
  ['阿比斯痕迹','waypoints','#84dfea',[21]],['阿比斯标石','hexagon','#cda5ff',[22]],
  ['宝箱','vault','#ffd58b',[18]],['洞穴','mountain','#eadbc3',[3]],
  ['钟楼','bell','#ffd295',[20]],['尖塔与圣所','church','#c8b5fa',[4,5,6,7]],
  ['营火','flame','#ff9d72',[9]],['工坊与水井','anvil','#f3cf95',[10,11,12,13,14,15,16,17]],
  ['矿物','pickaxe','#a8c5fb',Array.from({length:13},(_,i)=>23+i)],
  ['城镇与据点','castle','#d9e7ab',[0]],['地区','map','#aad9b0',[1]],
  ['隐藏空间','key-round','#efb2c2',[2]],['阿比斯','sparkles','#c9beff',[8]],
  ['我的标注','pin','#ffa288',[-1]]
]
const groupToCat=new Map(categories.flatMap((v,i)=>v[3].map(g=>[g,i])))
const special=[['角色位置','navigation','#fff5da'],['游戏目的地','flag','#ff8063'],['地图选点','map-pin','#f6d584']]
const cities=[1000016,1002220,1000258,1002172,1002247,1002376,1002461,1002433]
const activeDefault=()=>new Set([0,1,2,3,4,5,13])
const init=()=>({active:activeDefault(),filter:'all',zoom:4.4,fogMode:'shadow',search:'',focus:null,center:null,scroll:0,radius:250,traces:true,stones:false})
let view=init(),release=()=>{},source,base
export function resetMap(){release();view=init()}
const px=(x,z)=>[(x+13550)/12000,(4300-z)/12000]
const clamp=(x,min,max)=>Math.max(min,Math.min(x,max))
const n=x=>Math.round(x).toLocaleString('en-US')
function image(url){const img=new Image(); img.src=url;return img.decode().then(()=>img)}
async function load(){
  const [map,mini,nodes,regions,points,nexus,names,heights]=await Promise.all([
    image(host+'pywel.webp'),image(host+'pywel-thumb.webp'),json('nodes','world'),json('regions','world'),
    json('points'),json('nexus'),json('knowledge'),fetch(host+'height.bin').then(r=>r.arrayBuffer()).then(buf=>new Int16Array(buf))])
  const records=[]
  const groups=state.config.actions
  const travel=new Set(groups[21].keys)
  function add(p){
    p.cat=groupToCat.get(p.group)
    if(p.cat===undefined)return
    const [x,y,z]=p.xyz
    ;[p.u,p.v]=px(x,z)
    p.search=[p.name,p.code,p.id,p.key,categories[p.cat][0]].join(' ').toLowerCase()
    records.push(p)
  }
  const bellNames={Hernand:'埃尔南德',Pailune:'佩伦',Calphade:'卡尔佩德',Demeniss:'德梅尼斯',Delesyia:'德雷西亚',Varnia:'巴尔尼亚',Tashkalp:'塔什卡尔普',ScholastoneInstitute:'斯科拉斯敦研究院'}
  for(const [id,[group,x,y,z,code]] of Object.entries(points)){
    const key=group===21&&travel.has(nexus[id])?nexus[id]:0
    const label=group===21?'阿比斯痕迹':group===20?(bellNames[code.split('_').pop()]||'')+'之钟':names[groups[group].keys[0]]
    add({id,scene:id,key,group,xyz:[x,y,z],code,name:label||categories[groupToCat.get(group)][0]})
  }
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
  const labels=cities.filter(key=>nodes[key]).map(key=>({name:names[key],uv:px(nodes[key][0],nodes[key][2])}))
  return {map,mini,records,symbols,heights,labels}
}
export async function atlas(root){
  release()
  if(source!==state.doc.file.path){source=state.doc.file.path;view=init()}
  base??=load()
  const [data,save]=await Promise.all([base,api('map')])
  const fog=fogImage(save.overlay)
  let cover=null,studio=null
  const all=[...categories,...special]
  const seen=new Set(save.seen),taken=new Set(save.taken)
  const storage='pywel-pins:'+source
  let pins=[]
  try{pins=JSON.parse(localStorage.getItem(storage)||'[]')}catch{}
  const pos=(xyz,cat,id,name)=>{const [u,v]=px(xyz[0],xyz[2]);return {id,xyz,u,v,cat,name,key:0,group:-1,search:name.toLowerCase()}}
  const records=data.records.map(p=>({...p,done:p.key?!!save.levels[p.key]:seen.has(p.id)}))
  const extras=[]
  if(save.player)extras.push(pos(save.player,14,'me','玩家位置'))
  if(save.destination&&save.destination.some(v=>v!==0))extras.push(pos(save.destination,15,'dest','游戏目的地'))
  const player=extras.find(p=>p.id==='me')
  if(!view.center)view.center=player?[player.u,player.v]:[.5,.5]
  root.className='atlas'
  root.innerHTML=`<aside class="map-rail"><div class="map-hd">
    <div class="map-title"><h2>地图探索</h2><span>帕卫尔大陆</span></div>
    <label class="map-query">${icon('search',17)}<input type="search" placeholder="搜索地点、资源或编号" value="${esc(view.search)}"></label>
    <div class="map-switch">${[['all','全部'],['seen','已发现'],['missing','未发现']].map(([k,l])=>`<button data-mode="${k}">${l}</button>`).join('')}</div></div>
    <div class="map-stats"></div><div class="map-cats"></div>
    <div class="map-ops"><button id="fog-edit" ${fog?'':'disabled'} title="${fog?'使用画笔或矢量蒙版编辑迷雾':'当前迷雾格式不支持局部编辑'}">${icon('brush',16)}迷雾编辑</button><button id="reveal" ${save.fog?'disabled':''}>${icon('sun',16)}${save.fog?'迷雾已清除':'揭开全部迷雾'}</button></div></aside>
    <div class="viewport">
    <canvas id="terrain" tabindex="0" aria-label="帕卫尔地图，滚轮缩放，拖动平移，单击选择标记，右键添加标注"></canvas>
    <div class="map-top"><div class="map-legend">${icon('compass',18)}<b>帕卫尔</b><span></span>PYWEL</div>
      <button id="player-tool" title="查看玩家坐标并编辑位置" ${player?'':'disabled'}>${icon('navigation',17)}玩家位置</button>
      <button id="pin-tool" title="在地图上单击放置本地标注">${icon('map-pin-plus',17)}添加标注</button>
    </div>
    <div class="windrose"><span>N</span><svg viewBox="0 0 70 70"><g fill="none" stroke="#f7e7bb" stroke-width="1"><circle cx="35" cy="35" r="24"/><circle cx="35" cy="35" r="21"/><path d="m13 13 44 44M13 57l44-44M3 35h64"/></g><path fill="#ffefd2" d="M35 1 28 38l7-4 7 4z"/><path fill="#ab412d" d="M35 69 28 38l7-4 7 4z"/></svg></div>
    <div class="map-bar">
      <button id="me" title="定位角色" ${player?'':'disabled'}>${icon('locate-fixed',19)}</button>
      <button id="fit" title="查看全图">${icon('maximize-2')}</button>
      <button id="zoomIn" title="放大">${icon('plus',20)}</button>
      <output></output><button id="zoomOut" title="缩小">${icon('minus',20)}</button>
    </div>
    <div class="mini"><canvas width="300" height="300" title="地图缩略图 · 单击或拖动定位，滚轮缩放"></canvas></div>
    <div class="map-bottom"><span id="scale"></span><span id="coords"></span></div>
    <div class="fog-visibility" role="group" aria-label="迷雾显示模式">
      ${icon('cloud-fog',16)}<span>迷雾</span>${[['cover','覆盖'],['shadow','阴影'],['off','不显示']].map(([id,name])=>`<button data-fog-view="${id}" ${fog?'':'disabled'}>${name}</button>`).join('')}
    </div>
    <div class="map-tip" hidden></div><div class="map-detail" hidden></div></div>`
  const el=sel=>$(sel,root)
  const canvas=el('#terrain'),ctx=canvas.getContext('2d'),mini=el('.mini canvas'),mc=mini.getContext('2d')
  const rail=el('.map-cats'),box=el('.map-detail'),tip=el('.map-tip'),search=el('.map-query input')
  let width,height,size,x0,y0,visible=[],local=[],hits=[],frame=0,over=null,choosing=false,drag=null
  let preview=null,groundTimer
  const selected=()=>view.focus
  const allPoints=()=>records.concat(local)
  const matches=p=>view.filter==='all'||p.cat>=13||(view.filter==='seen')===p.done
  function updateList(){
    local=pins.map(p=>pos(p.xyz,13,p.id,p.name))
    const total=allPoints()
    const counts=categories.map(()=>[0,0])
    for(const p of total){counts[p.cat][1]++;if(p.done)counts[p.cat][0]++}
    const q=view.search.toLowerCase().trim()
    for(const b of root.querySelectorAll('[data-mode]'))b.classList.toggle('active',b.dataset.mode===view.filter)
    visible=total.filter(p=>matches(p)&&(q?p.search.includes(q):view.active.has(p.cat)))
    const stats=el('.map-stats')
    if(q){
      stats.innerHTML=`<span>匹配 ${n(visible.length)} 个标记</span><button class="ghost">清除搜索</button>`
      $('button',stats).onclick=()=>{search.value=view.search='';updateList();redraw()}
      rail.innerHTML=visible.slice(0,150).map(p=>`<button class="map-result">${icon(all[p.cat][1],17)}<div>${esc(p.name)}<small>${Math.round(p.xyz[0])}, ${Math.round(p.xyz[2])}</small></div>${p.done?icon('circle-check',15):''}</button>`).join('')+(visible.length>150?'<p>请缩小搜索范围以查看更多结果</p>':visible.length===0?'<p>没有符合条件的标记</p>':'')
      rail.querySelectorAll('button').forEach((b,i)=>b.onclick=()=>focus(visible[i]))
    }else{
      stats.innerHTML=`<span>标记图层</span><button class="ghost">${view.active.size===categories.length?'全部隐藏':'全部显示'}</button>`
      $('button',stats).onclick=()=>{view.active=view.active.size===categories.length?new Set():new Set(categories.keys());updateList();redraw()}
      rail.innerHTML=categories.map(([label,sym,color],i)=>`<button class="map-cat ${view.active.has(i)?'active':''}" aria-pressed="${view.active.has(i)}" style="--cat:${color}" title="${label} · ${n(counts[i][1])} 个标记"><span class="cat-ic">${icon(sym,18)}</span><span>${label}</span><small>${i===13?counts[i][1]:n(counts[i][0])+' / '+n(counts[i][1])}</small><i>${icon('check',12)}</i></button>`).join('')
      rail.querySelectorAll('button').forEach((b,i)=>b.onclick=()=>{if(view.active.has(i))view.active.delete(i);else view.active.add(i);updateList();redraw()})
    }
    updateFog()
  }
  function updateFog(){
    for(const b of root.querySelectorAll('[data-fog-view]'))b.setAttribute('aria-pressed',String(b.dataset.fogView===view.fogMode))
  }
  const geometry=()=>({x0,y0,width,height,scale:size/12000,center:[...view.center],zoom:view.zoom})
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
        ctx.drawImage(cover,11.4,11.6,1200,1200,x0,y0,size,size)
      }else{ctx.globalAlpha=.69;ctx.drawImage(fog,x0,y0,size,size)}
      ctx.restore()
    }
    ctx.textAlign='center';ctx.textBaseline='middle'
    const selection=selected()
    if(selection){
      const x=x0+selection.u*size,y=y0+selection.v*size,r=view.radius*size/12000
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
    const meters=[2000,1000,500,250,100,50,25].find(v=>v*size/12000<=120)||25
    el('#scale').style.width=meters*size/12000+'px'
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
    ctx.font=(view.zoom>2?'bold 17px ':'bold 13px ')+'"SimSun",serif'
    ctx.letterSpacing='2px';ctx.strokeStyle='#142220b0';ctx.lineWidth=3;ctx.lineJoin='round'
    ctx.shadowColor='#000';ctx.shadowBlur=4;ctx.fillStyle='#fff2ce'
    const placed=[]
    for(const {uv:[u,v],name} of data.labels){
      const cx=x0+u*size,cy=y0+v*size
      if(cx<0||cy<0||cx>width||cy>height)continue
      const half=ctx.measureText(name).width/2+3
      for(const [dx,dy] of [[0,-32],[0,35],[half+25,0],[-half-25,0],[0,-57],[0,62],[half+12,-35],[-half-12,-35]]){
        const x=cx+dx,y=cy+dy
        if(x-half<0||x+half>width||y<15||y>height-15)continue
        if(y<73&&x-half<465||y>height-195&&x+half>width-195)continue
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
    const r=hot?18:p.cat>=14?16:count>1?15:13
    ctx.save();ctx.translate(x,y)
    ctx.shadowColor='#030608af';ctx.shadowBlur=6;ctx.shadowOffsetY=2
    if(hot){ctx.beginPath();ctx.arc(0,0,r+4,0,7);ctx.strokeStyle='#fff3c6';ctx.lineWidth=1.5;ctx.stroke()}
    ctx.beginPath();ctx.arc(0,0,r,0,7)
    ctx.fillStyle=p.id==='me'?'#a3382a':hot?'#312e25':'#141e22f2';ctx.fill()
    ctx.shadowColor='transparent';ctx.lineWidth=p.cat>=14?2:1.5;ctx.strokeStyle=color;ctx.stroke()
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
    const p=pos([u*12000-13550,h===-32768?null:h,4300-v*12000],16,'point','地图选点')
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
    const travel=p.group===21,unknown=travel&&!p.key,plain=p.cat>=13
    const status=taken.has(p.id)?'已完成':p.done?'已发现':'未发现'
    const subtitle=plain?(p.cat===13?'仅保存在本机':p.cat===14?'当前存档 · 玩家坐标':'世界坐标'):label+'　·　'+status
    const canForget=p.key||p.group!==22&&!taken.has(p.id)
    const activeLabel=travel?'激活传送知识':p.group===22?'发现并完成挑战':p.key?'习得地点知识':'标记为已发现'
    box.innerHTML=`<div class="point-head" style="--poi:${color}"><span>${icon(symbol,22)}</span><div><h3>${esc(p.name)}</h3><small>${subtitle}</small></div><button class="ghost close-detail">${icon('x',16)}</button></div>
    ${!plain?`<p title="${esc(p.id)}">${esc(p.key?'知识 #'+p.key:p.code)}</p>`:''}
    <div class="xyz">${['X','Y','Z'].map((axis,i)=>`<label>${axis}<input type="number" step="any" aria-label="${axis} 坐标" value="${p.xyz[i]==null?'':Number(p.xyz[i].toFixed(3))}"></label>`).join('')}</div>
    <div class="ground-line"><label><input type="checkbox" checked id="snap-y">自动贴地</label>
      <button class="ghost" id="preview-point">${icon('crosshair',15)}预览位置</button></div>
    <p class="ground-hint" role="status"></p>
    <button id="move-player" class="primary" disabled>${icon('navigation',16)}${p.cat===14?'应用玩家位置':'设为玩家位置'}</button>
    ${save.canMovePlayer?'':'<p>仅支持编辑帕卫尔主世界的玩家位置。</p>'}
    ${!plain?unknown?'<p>未匹配传送知识，仅供定位。</p>':!p.done||canForget?`<button id="discover" class="${!p.done?'primary':''}">${icon(p.done?'eye-off':'map-pin-check',16)}${p.done?(p.key?'遗忘地点知识':'移除发现记录'):activeLabel}</button>`:'':''}
    ${p.group===18?'<p>发现图标不会领取宝箱奖励。</p>':travel&&!unknown?'<p>传送知识与场景发现记录分别保存。</p>':''}
    <div class="two"><button id="destination" title="设置游戏内导航目标">${icon('flag',15)}设为目的地</button>
    <button id="note">${icon(p.cat===13?'trash-2':'pin',15)}${p.cat===13?'移除标注':'本地标注'}</button></div>
    <div class="fog-zone"><label>范围模式<select id="radius">${[50,100,250,500].map(r=>`<option value="${r}" ${view.radius===r?'selected':''}>半径 ${r} m</option>`).join('')}</select></label>
    ${fog?`<div class="two"><button id="clearFog">${icon('sun',15)}揭开迷雾</button><button id="addFog">${icon('cloud-fog',15)}恢复迷雾</button></div>`:''}
    <div class="range-travel"><div>范围内的传送点</div>
      <label><input type="checkbox" id="range-traces" ${view.traces?'checked':''}>阿比斯痕迹<small></small></label>
      <label><input type="checkbox" id="range-stones" ${view.stones?'checked':''}>阿比斯标石<small></small></label>
      <div class="two">${[['enable','启用'],['disable','禁用'],['invert','反向']].map(([a,label])=>`<button data-travel="${a}">${label}</button>`).join('')}</div>
      <p id="travel-hint"></p></div></div>`
    $('.close-detail',box).onclick=close
    if(el('#discover'))el('#discover').onclick=async()=>{
      if(p.done){
        if(!await confirmBox('移除探索记录',p.name+' 的'+(p.key?'知识和学习来源将被清除。':'发现记录会被移除。')+'已经触发的任务和奖励不会自动回退。','移除'))return
        await change(p.key?'forgetMap':'unmark',p.key?{key:p.key}:{scene:p.scene},'移除探索 · '+p.name)
      }else{
        if(p.group===22&&!await confirmBox('发现阿比斯标石','此操作会尝试完成标石对应的挑战，可能影响任务进度。','继续'))return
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
      if(!xyz.every(Number.isFinite))throw Error('请补全 X、Y、Z 坐标，水面等区域无法估算高度。')
      return xyz
    }
    function statusLine(message,warning=false){
      hint.textContent=message
      hint.classList.toggle('warning',warning)
      const ready=fields.every(i=>Number.isFinite(i.valueAsNumber))
      dest.disabled=!ready
      note.disabled=p.cat!==13&&!ready
      move.disabled=!save.canMovePlayer||!snap.checked||!ready||keepSaved
    }
    function sample(delay=0){
      const seq=++request,{x,z}=horizontal()
      clearTimeout(groundTimer)
      const edited=east.value!==original[0]||north.value!==original[1]
      const inside=x>=-13550&&x<-1550&&z<=4300&&z>-7700
      locate.disabled=!inside
      preview=edited&&inside?px(x,z):null
      redraw()
      alt.readOnly=snap.checked
      keepSaved=p.cat===14&&!edited
      if(!snap.checked){
        statusLine('手动 Y 仅用于导航和标注。移动玩家需开启自动贴地。')
        return
      }
      if(keepSaved){
        alt.value=fmt(p.xyz[1])
        statusLine('当前为存档原坐标，修改 X 或 Z 后自动计算地面 Y。')
        return
      }
      alt.value=''
      if(!inside)return statusLine(Number.isFinite(x)&&Number.isFinite(z)?'坐标超出地表范围，请重新选点。':'请输入有效的 X、Z 坐标。',true)
      statusLine('正在读取地形高度…')
      groundTimer=setTimeout(async()=>{
        try{
          const result=await api('ground',{x,z})
          if(seq!==request||!alt.isConnected)return
          alt.value=fmt(result.y)
          relief=result.relief
          const difference=p.cat!==16&&!edited&&y!=null&&Math.abs(y-result.y)>3
          if(relief>2)statusLine(`附近地形高差 ${relief.toFixed(1)} 米，建议另选平地。`,true)
          else if(difference)statusLine(`标记原始 Y 为 ${fmt(y)}，落点已调整到地表。`,true)
          else statusLine('Y 已贴合地表，不含桥面、建筑楼层或洞穴。')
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
      const caution=relief>2?`附近高差约 ${relief.toFixed(1)} 米，落点可能位于陡坡，建议选择平坦地面。`:'地形高度不包含桥面、室内楼层、洞穴或空中平台。'
      if(!await confirmBox('修改玩家位置',`当前 X / Y / Z\n${values(player.xyz)}\n\n落点 X / Y / Z\n${values(target)}\n\n${caution} 此操作仅暂存坐标，写入并读档后生效。`,'暂存位置'))return
      view.focus=player
      await change('player',{x,z},`玩家位置 · X ${fmt(x)}  Y ${fmt(target[1])}  Z ${fmt(z)}`)
    }
    dest.onclick=()=>change('destination',snap.checked&&!keepSaved?horizontal():{xyz:getCoords()},'设置目的地 · '+p.name)
    sample()
    note.onclick=async()=>{
      if(p.cat===13){
        pins=pins.filter(m=>m.id!==p.id)
        localStorage.setItem(storage,JSON.stringify(pins));updateList();close()
      }else await addPin({...p,xyz:getCoords()})
    }
    const nearby=records.filter(r=>r.group===21||r.group===22)
    const insideRange=()=>nearby.filter(r=>(r.xyz[0]-x)**2+(r.xyz[2]-z)**2<=view.radius**2)
    function syncRange(){
      const covered=insideRange()
      const relevant=covered.filter(r=>r.group===21?view.traces&&r.key:view.stones)
      for(const [key,group] of [['traces',21],['stones',22]]){
        const rows=covered.filter(r=>r.group===group&&(group===22||r.key))
        $('small',el('#range-'+key).parentElement).textContent=rows.filter(r=>r.done).length+' / '+rows.length+' 已启用'
      }
      const skipped=covered.filter(r=>r.group===21&&!r.key).length
      el('#travel-hint').textContent='以所选标记为中心，独立于迷雾。'+(skipped&&view.traces?'跳过 '+skipped+' 处未匹配的痕迹。':'')+(view.stones?'标石仅修改发现记录，保留挑战进度。':'')
      for(const b of box.querySelectorAll('[data-travel]')){
        const action=b.dataset.travel
        const affected=relevant.filter(r=>action==='invert'||r.done===(action==='disable'))
        b.disabled=!affected.length
        b.onclick=async()=>{
          const up=affected.filter(r=>!r.done).length,down=affected.length-up
          const kinds=[view.traces?'阿比斯痕迹':'',view.stones?'阿比斯标石':''].filter(Boolean).join('、')
          const label=`${b.textContent}${kinds} · ${view.radius} m`
          if(!await confirmBox(label,`启用 ${up} 处，禁用 ${down} 处。迷雾和挑战进度保持不变。`,'确认应用'))return
          await change('rangeTravel',{x,z,radius:view.radius,traces:view.traces,stones:view.stones,action},label)
        }
      }
    }
    el('#radius').onchange=e=>{view.radius=+e.target.value;syncRange();redraw()}
    for(const kind of ['traces','stones'])el('#range-'+kind).onchange=e=>{view[kind]=e.target.checked;syncRange()}
    syncRange()
    if(fog){
      const paint=reveal=>change('paint',{x,z,radius:view.radius,reveal},(reveal?'揭开':'恢复')+'迷雾 · '+view.radius+' m')
      el('#clearFog').onclick=()=>paint(true)
      el('#addFog').onclick=()=>paint(false)
    }
    redraw()
  }
  async function addPin(p){
    const title=p.cat===16?'标注 '+(pins.length+1):p.name
    const answer=dialog('添加标注',`<p>本地标注仅在编辑器中显示，按存档槽分别保存。</p><input maxlength="40" class="field" placeholder="标注名称" value="${esc(title)}">`,[['','取消'],['add','添加','primary']],'pin')
    $('#modal .field').select()
    if(await answer!=='add')return
    const name=$('#modal .field').value.trim()
    if(!name)return toast('请输入标注名称')
    pins.push({id:crypto.randomUUID(),name,xyz:p.xyz})
    localStorage.setItem(storage,JSON.stringify(pins))
    view.active.add(13);view.search=search.value=''
    updateList();detail(local.at(-1))
  }
  function choose(value){
    choosing=value;el('#pin-tool').classList.toggle('active',value)
    canvas.classList.toggle('placing',value)
    if(value)toast('单击地图添加本地标注，按 Esc 取消')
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
      box.innerHTML=`<div class="point-head"><h3>附近标记</h3><button class="ghost close-detail">${icon('x')}</button></div>`+hit.members.map(p=>`<button class="map-result">${icon(all[p.cat][1],16)}${esc(p.name)} · Y ${Math.round(p.xyz[1])}</button>`).join('')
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
      tip.textContent=h.members.length>1?h.members.length+' 个标记 · 点击展开':hit.name+(hit.cat<13?(hit.done?' · 已发现':' · 未发现'):'')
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
    if(await confirmBox('揭开全部迷雾','将整个存档的迷雾网格设为可见。地点、宝箱和传送点的发现记录会保持原样。','全部揭开'))await change('reveal',{},'揭开全部迷雾')
  }
  root.querySelectorAll('[data-mode]').forEach(b=>b.onclick=()=>{view.filter=b.dataset.mode;updateList();redraw()})
  search.oninput=()=>{view.search=search.value;updateList();redraw()}
  updateList()
  rail.scrollTop=view.scroll
  rail.onscroll=()=>{if(root.isConnected)view.scroll=rail.scrollTop}
  refreshGeometry()
  if(view.focus){
    const p=[...allPoints(),...extras].find(v=>v.id===view.focus.id)
    if(p?.id==='me')focus(p)
    else if(p||view.focus.cat===16)detail(p||view.focus);else close()
  }
  const onKey=e=>{if(!studio&&root.isConnected&&!$('#modal').open&&e.key==='Escape'){close();choose(false)}}
  document.addEventListener('keydown',onKey)
  const observer=new ResizeObserver(refreshGeometry)
  observer.observe(canvas)
  release=()=>{studio?.dispose();clearTimeout(groundTimer);observer.disconnect();document.removeEventListener('keydown',onKey);cancelAnimationFrame(frame)}
}
