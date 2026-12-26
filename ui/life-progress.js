import { relationshipPage } from './relationships.js'
import { $, api, change, confirmBox, dialog, esc, icon, json, openTab, state, toast } from './app.js'
import { t } from './i18n.js'
import { renderLifeCollection } from './dlc-progress.js'
import { filteredLife, guideBody, lifePage, lifeSelection } from './life-model.js'
import { dyeDialog } from './dye-dialog.js'
import { craftDialog } from './craft-dialog.js'

const pages=()=>({
  heroes:['heart-pulse',t('角色状态','Playable characters')],
  friends:['heart',t('好感度与羁绊','Friendship & bonds')],
  dyes:['paintbrush',t('装备染色','Gear dyes')],
  fishing:['waves',t('钓鱼纪录','Fishing records')],
  fish:['leaf',t('营地池塘','Camp pond')],
  insect:['sprout',t('昆虫采集箱','Insect enclosure')],
  furniture:['house',t('家具图鉴','Housing book')],
  collection:['archive',t('收藏箱','Collection box')],
  guides:['book-open-text',t('教学指南','Play Guide')],
  tips:['message-circle',t('教学提示记录','Tip history')],
  stations:['anvil',t('制作设施','Crafting stations')],
  resources:['pickaxe',t('矿物点位','Mining sites')],
  manuals:['hammer',t('制作手册','Crafting manuals'),14],
  memory:['sparkles',t('记忆碎片','Memory fragments'),77],
  gather:['wheat',t('采集物','Gatherables'),5],
  collectibles:['boxes',t('收藏品','Collectibles'),9],
  wildlife:['bird',t('生命体','Creatures'),4],
  bosses:['skull',t('首领','Bosses'),11],
  mounts:['shield',t('坐骑','Mounts'),15],
  people:['user-round',t('人物','People'),2],
  factions:['castle',t('势力','Factions'),8],
  territory:['map',t('领土','Territories'),6],
  adventure:['compass',t('冒险','Adventure'),19],
  questRecords:['scroll-text',t('任务知识','Quest knowledge'),7],
  documents:['file-text',t('记录物','Documents'),98]
})
const filters=()=>({search:'',group:'',status:'',scroll:0,page:0})
let section='heroes',session='',rail=0,filter=filters()
const art=(item,symbol)=>/^catalog\/icons\/\d+\.webp$/.test(item?.icon)
  ? `<img loading="lazy" draggable="false" alt="" src="https://catalog.pywel.local/${item.icon.slice(8)}">` : icon(symbol,20)
const keyName=(table,key)=>{const v=table?.[key];return v&&(t(v.name,v.en)||v.name||v.en)||'#'+key}
const addButton=(action,label,cls='',enabled=true)=>`<button data-do="${action}" class="${cls}" ${enabled?'':'disabled'}>${esc(label)}</button>`
const header=(symbol,name,progress,help)=>`<div class="dlc-title"><h2>${icon(symbol,23)}${esc(name)}</h2><span>${esc(progress)}</span></div><p class="dlc-intro">${esc(help)}</p>`
const asDictionary=r=>({...r,search:[r.key,r.name,r.subtitle,r.extra,r.group].join(' ').normalize('NFKC').toLowerCase()})

function heroes(body,data,names){
  const [symbol,title]=pages().heroes
  body.innerHTML=header(symbol,title,t(`${data.rows.length} 名角色`,`${data.rows.length} characters`),
    t('这里修改当前生命值和 MP。上限仍由技能、装备和游戏状态决定。缺少记录的角色或数值不会被创建。','Edit current HP and MP. Skills, gear and in-game effects determine the limits. Missing characters or stats are left alone.'))+
    `<div class="hero-vitals">${data.rows.map(r=>`<form class="vital-card">
      <h3>${icon(r.main?'crown':'shield',22)}${esc(keyName(names,r.key))}<small>${r.main?t('当前角色','Active'):t('同行角色','Party')}</small></h3>
      ${['hp','mp'].map((k,i)=>`<label>${icon(i?'zap':'heart',16)}${i?'MP':t('生命值','HP')}
        <input name="${k}" type="text" inputmode="numeric" pattern="[0-9]{1,19}" required value="${esc(r[k]??'')}" ${r[k]==null?'disabled':''}></label>`).join('')}
      <button type="submit" class="primary" disabled>${t('应用数值','Apply values')}</button>
    </form>`).join('')}</div>`
  body.querySelectorAll('form').forEach((form,index)=>{
    const r=data.rows[index]
    const edited=()=>Object.fromEntries(['hp','mp'].filter(k=>r[k]!=null&&r[k]!==form.elements[k].value).map(k=>[k,form.elements[k].value]))
    form.oninput=()=>$('button',form).disabled=!Object.keys(edited()).length||!form.checkValidity()
    form.onsubmit=async e=>{
      e.preventDefault()
      const values=edited()
      if(!form.checkValidity()||!Object.keys(values).length)return
      if(Object.entries(values).some(([k,v])=>BigInt(v)>9223372036854775807n||k==='hp'&&BigInt(v)<1n))
        return toast(t('生命值至少为 1，数值不能超过有符号 64 位整数上限。','HP must be at least 1. Values must fit in a signed 64-bit integer.'))
      await change('editProgress',{kind:'heroes',key:r.key,number:r.number,...values},title+' · '+keyName(names,r.key))
    }
  })
}

async function describe(kind,root){
  if(root){
    const [levels,names,tree,manuals]=await Promise.all([
      api('knowledge'),json('knowledge'),json('knowledge-groups'),root===14&&json('craft-manuals')
    ])
    const rows=tree.groups[root].members.filter(key=>state.config.levels[key]).map(key=>{
      const path=tree.paths[key].slice(1).map(id=>tree.groups[id]?.name).filter(Boolean)
      const level=levels[key]||0,max=state.config.levels[key]
      return {key,level,max,done:level>0,name:names[key]||'#'+key,group:path[0],subtitle:[...path,'#'+key].join(' · '),
        status:level?`${level} / ${max}`:t('未习得','Unlearned')}
    })
    const note=root===77?t('习得记忆碎片会同时补全共用的知识标记。遗忘只移除选中的记录。','Learning a fragment includes its shared journal key. Forgetting removes only selected entries.'):
      root===14?t('可批量习得或遗忘手册。打开配方可查看背包中缺少的材料并补齐。制作设施和工匠仍需在游戏内解锁。','Learn or forget manuals in bulk. Open a recipe to check your inventory and add missing materials. Station and artisan requirements still apply.'):
      t('修改图鉴知识和等级。不会发放物品、完成任务、招募伙伴或改变首领生死。','Edit knowledge and levels. Items, quests, recruitment and boss encounters stay unchanged.')
    return {rows,note,manuals}
  }
  const data=await api('progress',{kind})
  if(kind==='guides'||kind==='tips'){
    const catalog=await json('play-guides'),known=new Set(data.keys),tips=kind==='tips'
    const rows=Object.entries(catalog).sort((a,b)=>a[1].order-b[1].order).map(([id,x])=>{
      const key=+id,done=known.has(key),group=t(x.group,x.groupEn),name=t(x.name,x.en)
      return {key,name,group,done,editable:tips||x.journal,extra:[x.name,x.en,x.code].join(' '),description:guideBody(t(x.description,x.descriptionEn)),
        subtitle:group+' · #'+key,status:tips?(done?t('已显示','Shown'):t('未显示','Unseen')):!x.journal?t('临时提示','Popup only'):done?t('已登记','Registered'):t('未登记','Unregistered')}
    })
    if(tips)return {rows,note:t('单独修改提示是否已显示，包含临时弹窗。重置后仍需满足触发条件。此操作不会更改教学指南、任务或奖励。',
      'Mark tips as shown or reset their history, including temporary popups. Conditions must still be met for a tip to reappear. Play Guide entries, quests and rewards stay unchanged.')}
    return {rows,note:t('登记或移除教学条目。点击详情可阅读教学内容。临时提示和已显示标记请在「教学提示记录」中编辑。','Register or remove Play Guide entries. Open details to read the text. To edit temporary tips and shown flags, open Tip history.')}
  }
  if(kind==='fishing'){
    const [names,tree]=await Promise.all([json('knowledge'),json('knowledge-groups')])
    const rows=data.rows.map(r=>{
      const group=tree.groups[r.group]?.name||'#'+r.group
      return {...r,extra:r.name,name:names[r.key]||r.name,group,subtitle:group+' · #'+r.key,done:r.size!=null,
        editable:r.supported&&(r.ready||data.first),status:r.size!=null?parseFloat(r.size.toFixed(3))+' cm':!r.supported?t('仅知识','Knowledge only'):t('暂无纪录','No record')}
    })
    return {...data,rows,note:t('先习得鱼种知识，再填写最大尺寸，单位为厘米。未确认支持纪录的品种仅提供知识编辑。','Learn each species before entering its best size in centimetres. Species without verified record support offer knowledge only.')+
      (data.first?t(' 首次写入功能为实验性功能。',' First-record creation is experimental.'):!rows.some(r=>r.ready)?t(' 请先在游戏里钓鱼后保存。',' Catch a fish in game and save first.'):'')}
  }
  if(kind==='dyes'){
    const [items,names,labels]=await Promise.all([json('items'),json('characters'),json('dye-groups')])
    const rows=data.rows.map(r=>{
      const item=items[r.key],group=r.source==='Equipment'?t('身上装备','Equipped'):r.source==='Mercenary'?keyName(names,r.owner):
        r.bag===2?t('背包','Backpack'):r.bag===8?t('个人仓库','Storage'):t('衣柜','Wardrobe')
      return {...r,item,group,name:item?.name||'#'+r.key,extra:[r.serial,item?.zh,item?.en,item?.code].join(' '),done:r.parts.length>0,
        editable:(data.ready||data.first)&&r.slots.length>0,subtitle:`${group} · ${t('栏位','Slot')} ${r.slot+1} · #${r.key}`,
        status:t(`已染 ${r.parts.length} / ${r.slots.length}`,`${r.parts.length} / ${r.slots.length} dyed`)}
    }).sort((a,b)=>Number(b.source==='Equipment')-Number(a.source==='Equipment'))
    return {...data,rows,labels,note:t('选择装备后可分别为部位上色、调整纹理和污渍，或还原原色。图标为原图，实际颜色以游戏为准。','Edit part colours, textures, grime and symbols, or reset parts. Original icons are shown. Check the final colour in game.')+
      (data.first?t(' 此存档首次染色为实验性功能。',' First-time dyeing is experimental.'):!data.ready?t(' 请先在游戏中染色并保存。',' Dye an item in game and save first.'):'')}
  }
  if(kind==='fish'||kind==='insect'){
    const [items,names]=await Promise.all([json('items'),json('characters')])
    const rows=data.rows.map(r=>{
      const item=items[r.item],group=r.unique?t('唯一品种','Unique'):t('普通品种','Regular')
      return {...r,group,extra:[item?.zh,item?.en,item?.code,keyName(names,r.key)].join(' '),item,name:item?.name||keyName(names,r.key),
        done:r.owned.length>0,editable:r.add||r.owned.some(c=>c.canRemove),subtitle:`${group} · #${r.key} · ${t('物品','Item')} ${r.item}`,
        status:t(`现有 ${r.owned.length} 只`,`${r.owned.length} kept`)}
    })
    return {rows,progress:t(`普通 ${data.count} / ${data.limit} · 唯一 ${data.unique}`,`Regular ${data.count} / ${data.limit} · Unique ${data.unique}`),
      note:data.canAdd?t('新增个体沿用本设施的放置位置。移除不会返还物品。保留至少一只以便后续添加。','New residents use an existing placement. Removing one returns no item. Keep one resident to allow future additions.'):
        t('请先在游戏中向这个设施放入一个同类个体并保存，以获得有效的放置位置。','Place a resident of this type in the facility and save in game first to establish a valid position.')}
  }
  const [points,names]=await Promise.all([json('points'),json('knowledge')])
  const seen=new Set(data.seen)
  const rows=[]
  for(const [scene,[n,x,y,z,code]] of Object.entries(points)){
    if(kind==='stations'?n<9||n>17:n<23||n>35)continue
    const key=state.config.actions[n].keys[0],group=names[key]||code,done=seen.has(scene)&&!!data.levels[key]
    rows.push({scene,key:scene,n,group,name:group,extra:[code,scene,key].join(' '),done,subtitle:`X ${Math.round(x)} · Y ${Math.round(y)} · Z ${Math.round(z)}`,
      status:done?t('已发现','Discovered'):seen.has(scene)?t('待补知识','Needs knowledge'):t('未发现','Undiscovered')})
  }
  rows.sort((a,b)=>a.n-b.n)
  return {rows,note:t('按类型或坐标定位并标记发现。同步对应的地图知识，保留迷雾、采集状态和任务进度。','Find by type or coordinates and mark discovered. Includes the shared map knowledge. Fog, harvest state and quests are preserved.')}
}

function listView(body,kind,info,data){
  const [symbol,title,root]=info,rows=data.rows.map(asDictionary)
  const sites=kind==='stations'||kind==='resources',tips=kind==='tips',guides=kind==='guides'||tips
  const done=rows.filter(r=>r.done&&r.editable!==false).length
  const groups=[...new Set(rows.map(r=>r.group).filter(Boolean))]
  if(filter.group&&!groups.includes(filter.group))filter.group=''
  if(sites&&!filter.group)filter.group=groups[0]||''
  const progress=data.progress||(guides?`${done} / ${rows.filter(r=>r.editable).length}`:`${rows.filter(r=>r.done).length} / ${rows.length}`)
  const actions=root?['forget','learn','max']:guides?['forget','learn']:sites?['learn']:[]
  const words={learn:tips?t('设为已显示','Mark shown'):guides?t('登记','Register'):sites?t('发现','Discover'):t('习得','Learn'),
    max:t('满级','Max'),forget:tips?t('重置','Reset'):guides?t('移除','Remove'):t('遗忘','Forget')}
  body.innerHTML=header(symbol,title,progress,data.note)+`<div class="dlc-tools">
      <input type="search" value="${esc(filter.search)}" placeholder="${sites?t('搜索坐标或编号','Search coordinates or ID'):t('搜索名称或编号','Search name or ID')}" aria-label="${t('搜索','Search')}">
      <select class="life-group" aria-label="${t('分类','Category')}">${sites?'':`<option value="">${t('全部分类','All categories')}</option>`}
        ${groups.map(g=>`<option ${filter.group===g?'selected':''}>${esc(g)}</option>`).join('')}</select>
      <select class="life-state" aria-label="${t('状态','Status')}">
        <option value="">${t('全部状态','All states')}</option>
        <option value="open">${root?t('未习得','Unlearned'):t('未完成 · 可编辑','Incomplete · Editable')}</option>
        <option value="done">${root?t('已习得','Learned'):t('已有记录','Recorded')}</option>
        ${rows.some(r=>r.editable===false)?`<option value="locked">${t('只读','Read-only')}</option>`:''}
      </select>
    </div><div class="life-results"></div><div class="life-foot"></div>`
  const list=$('.life-results',body),foot=$('.life-foot',body)
  const reset=(k,v)=>{filter[k]=v;filter.page=filter.scroll=0;draw()}
  $('.life-state',body).value=filter.status
  $('.life-state',body).onchange=e=>reset('status',e.target.value)
  $('.life-group',body).onchange=e=>reset('group',e.target.value)
  $('input[type=search]',body).oninput=e=>reset('search',e.target.value)
  list.onscroll=()=>{if(list.isConnected&&section===kind)filter.scroll=list.scrollTop}

  async function apply(targets,action,batch=false){
    const keys=lifeSelection(targets,action)
    if(!keys.length)return
    const label=words[action]+' · '+(batch?title+' × '+keys.length:targets[0].name)
    let args={kind,keys}
    if(sites)args={kind,scenes:keys,group:targets[0].n}
    else if(guides)args.register=action==='learn'
    else args={kind:'journal',keys,root,action}
    const warning=root&&action==='forget'?t('遗忘会清除学习来源。已触发的游戏事件无法随之回退。','This clears learning sources. Events already triggered in game will remain.'):data.note
    const message=(batch?t(`将修改当前筛选下跨页匹配的 ${keys.length} 项，记为一次操作。\n`,`This edits ${keys.length} matching entries across all pages as one action.\n`):'')+warning
    if((tips||batch||action==='forget')&&!await confirmBox(label,message,words[action]))return
    await change('editProgress',args,label)
  }

  function buttons(r){
    if(root){
      const manual=root===14?addButton('craft',data.manuals[r.key]?.options?.length?t('配方与补料','Recipe & materials'):t('查看说明','Read manual')):''
      return manual+addButton(r.done?'forget':'learn',r.done?words.forget:words.learn)+(r.max>1&&r.level<r.max?addButton('max',words.max):'')
    }
    if(guides)return addButton('read',t('详情','Details'))+(r.editable?addButton(r.done?'forget':'learn',r.done?words.forget:words.learn):'')
    if(sites)return addButton('map',t('定位','Locate'))+(r.done?'':addButton('learn',words.learn))
    if(kind==='dyes')return addButton('dye',t('染色','Dye'),'',r.editable)
    if(kind==='fishing')return (!r.level&&state.config.levels[r.key]?addButton('species',words.learn):'')+
      (r.done&&r.supported?addButton('remove',t('删除','Delete')):'')+(r.editable&&r.level?addButton('size',t('尺寸','Size')):'')
    return (r.owned.some(c=>c.canRemove)?addButton('remove',t('移除','Remove')):'')+addButton('add',t('添加','Add'),'',r.add)
  }
  async function actionOn(r,action){
    if(action==='map'){state.siteToShow=r.scene;return openTab('atlas')}
    if(action==='craft'&&root===14)return craftDialog(r.key,r.name)
    if(action==='dye')return dyeDialog(r,data)
    if(action==='read')return dialog(r.name,`<p>${esc(r.description)}</p><small>${esc(r.subtitle)}</small>`,undefined,'book-open')
    if(action==='species')return change('learn',{key:r.key,action:'learn',value:1},t('习得鱼种 · ','Learn species · ')+r.name)
    if(kind==='fishing'){
      const args={kind,key:r.key,action},label=title+' · '+r.name
      if(action==='size'){
        const note=data.first?t('会添加 2.07 钓鱼纪录结构。编辑器已能回读，游戏内效果尚待确认。建议另存新槽位。','This creates the 2.07 fishing record structure. Verified by reopening in Pywel only. Save to a new slot.'):''
        const ask=dialog(label,`<p>${t('最大尺寸，单位为厘米，范围大于 0 至 1000。','Best size in centimetres, greater than 0 and up to 1,000.')} ${esc(note)}</p>
          <input type="number" class="field" aria-label="cm" min="0" max="1000" step="any" required value="${r.size??''}">`,
          [['',t('取消','Cancel')],['ok',t('应用','Apply'),'primary']],'waves')
        const input=$('#modal .field')
        input.focus()
        if(await ask!=='ok')return
        args.size=input.valueAsNumber
        if(!input.checkValidity()||!(args.size>0))return toast(t('请输入有效尺寸。','Enter a valid size.'))
        args.allowFirst=data.first
      }else if(!await confirmBox(label,t('删除该鱼种的尺寸纪录，保留鱼种知识。','Delete this size record and keep the species knowledge.'),t('删除','Delete')))return
      return change('editProgress',args,label+(action==='size'?' · '+args.size+' cm':t(' · 删除',' · Delete')))
    }
    if(kind==='fish'||kind==='insect'){
      const args={kind,key:r.key,action}
      const label=title+' · '+(action==='remove'?t('移除','Remove'):t('添加','Add'))+' '+r.name
      if(action==='remove'){
        const choices=r.owned.filter(c=>c.canRemove)
        const select=dialog(label,`<p>${t('选择要移除的个体。移除后不会返还物品。如果移除最后一只，需要重新在游戏中放入个体才能继续添加。','Select an individual. No item is returned. Removing the last resident requires placing one in game again before adding more.')}</p>
          <select class="field">${choices.map(c=>`<option value="${esc(c.number)}">#${esc(c.number)}</option>`).join('')}</select>`,[['',t('取消','Cancel')],['ok',t('移除','Remove')]],symbol)
        if(await select!=='ok')return
        args.number=$('#modal .field').value
      }
      return change('editProgress',args,label)
    }
    return apply([r],action)
  }

  function draw(){
    const matched=filteredLife(rows,filter)
    const {page,count,shown}=lifePage(matched,filter.page)
    filter.page=page
    list.innerHTML=shown.map((r,i)=>`<div class="life-row ${r.done?'complete':''}" data-row="${i}">
      <i>${art(r.item,symbol)}</i><div><strong>${esc(r.name)}</strong><small title="${esc(r.subtitle)}">${esc(r.subtitle)}</small></div>
      <span>${esc(r.status)}</span><div class="life-buttons">${buttons(r)}</div></div>`).join('')||`<p class="dlc-none">${t('没有匹配记录','No matching entries')}</p>`
    list.scrollTop=filter.scroll
    list.onclick=e=>{
      const b=e.target.closest('button[data-do]')
      if(b&&!b.disabled)return actionOn(shown[b.closest('[data-row]').dataset.row],b.dataset.do)
    }
    foot.innerHTML=`<div class="life-pages"><small>${t(`${matched.length} 项`,`${matched.length} matches`)}</small>
      <button data-dir="-1" aria-label="${t('上一页','Previous')}" ${page===0?'disabled':''}>${icon('chevron-left',14)}</button>${page+1} / ${count}
      <button data-dir="1" aria-label="${t('下一页','Next')}" ${page+1===count?'disabled':''}>${icon('chevron-right',14)}</button>
    </div>${actions.length?`<small>${t('筛选结果','All matches')}</small>`:''}${actions.map(action=>{
      const n=lifeSelection(matched,action).length
      return addButton(action,words[action]+' · '+n,action==='learn'?'primary':'',n>0)
    }).join('')}`
    foot.querySelectorAll('[data-do]').forEach(b=>b.onclick=()=>apply(matched,b.dataset.do,true))
    foot.querySelectorAll('[data-dir]').forEach(b=>b.onclick=()=>{filter.scroll=0;filter.page+=Number(b.dataset.dir);draw()})
  }
  draw()
}

export async function lifeProgress(root){
  const identity=state.doc.file.path+'|'+state.config.dlc
  if(session!==identity){session=identity;section='heroes';filter=filters();rail=0}
  if(state.relationshipTarget){section='friends';rail=0}
  const all=pages()
  root.className='pane dlc-progress life-progress'
  root.innerHTML=`<aside><h2>${t('生活与图鉴','Life & Journal')}</h2>
    ${Object.entries(all).map(([k,[symbol,title]])=>`${k==='manuals'?`<hr><h4>${t('分类知识','Knowledge')}</h4>`:''}<button data-life="${k}">${icon(symbol,17)}${esc(title)}</button>`).join('')}</aside><section></section>`
  const body=$('section',root),aside=$('aside',root)
  aside.scrollTop=rail
  aside.onscroll=()=>{if(aside.isConnected)rail=aside.scrollTop}
  let request=0
  async function load(kind){
    const ticket=++request
    if(section!==kind){section=kind;filter=filters()}
    root.querySelectorAll('[data-life]').forEach(b=>b.classList.toggle('active',kind===b.dataset.life))
    body.textContent=t('正在读取…','Loading…')
    const active=()=>ticket===request&&body.isConnected
    try{
      if(kind==='heroes'){
        const [data,names]=await Promise.all([api('progress',{kind}),json('characters')])
        if(active())heroes(body,data,names)
      }else if(kind==='friends'){
        await relationshipPage(body,active)
      }else if(['furniture','collection'].includes(kind)){
        const values=await Promise.all([api('progress',{kind}),json('items'),kind==='collection'&&json('knowledge')])
        if(active())renderLifeCollection(body,kind,...values,identity)
      }else{
        const data=await describe(kind,all[kind][2])
        if(active())listView(body,kind,all[kind],data)
      }
    }catch(e){if(active())body.textContent=e.message}
  }
  root.querySelectorAll('[data-life]').forEach(b=>b.onclick=()=>load(b.dataset.life))
  await load(section)
}
