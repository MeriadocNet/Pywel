import { $, api, change, confirmBox, esc, icon, json, state } from './app.js'
import { t } from './i18n.js'

let section='plots', file, scroll=0
const filter={ text:'', group:'', status:'', learn:false }
function reset(){
  scroll=0
  Object.assign(filter,{text:'',group:'',status:'',learn:false})
}

function pages(){
  return {
    plots:['castle',t('住宅地块','House plots'),t('激活','Activate'),
      t('激活地块会习得地点知识，完成建造标记并添加一栋小型住宅。已有住宅和自由建筑保持原样。请先结束相关派遣。',
        'Activation learns the location, marks construction complete and adds a compact house. Existing homes and custom builds stay intact. Finish related dispatches first.')],
    furniture:['hammer',t('家具图鉴','Housing book'),t('登记','Register'),
      t('登记后可在游戏中消耗营地资源摆放。登记不会消耗物品，也不会直接放置家具。',
        'Register designs to place furniture for camp resources in game. Registration keeps your items and leaves your layout intact.')],
    collection:['archive',t('收藏箱','Collection box'),t('收藏','Collect'),
      t('只补入缺少的收藏品，已在其他物品栏的不会重复添加。任务文件将记为已移出任务背包。',
        'Add missing collectibles only. Items in other bags stay there. Quest documents are marked as moved out of the quest bag.')],
    friends:['heart',t('友好度与羁绊','Friendship & bonds'),t('应用','Apply'),
      t('只编辑已记录的关系。友好度可设为 0 到 100。角色羁绊只能提高，后续剧情需在游戏中对话推进。',
        'Edit existing relationships only. Friendship ranges from 0 to 100. Bonds can only increase. Talk to the NPC in game to progress the story.')]
  }
}

const art=(item,symbol)=>/^catalog\/icons\/\d+\.webp$/.test(item?.icon)
  ? `<img loading="lazy" draggable="false" alt="" src="https://catalog.pywel.local/${item.icon.slice(8)}">` : icon(symbol,22)

function render(body,kind,data,items,names,characters){
  const [symbol,title,verb,help]=pages()[kind]
  const friends=kind==='friends',box=kind==='collection'
  const nameOf=id=>{const c=characters?.[id];return c&&(t(c.name,c.en)||c.en||c.name)||'#'+id}
  const rows=data.rows.map(r=>{
    const item=items?.[r.item]
    const name=friends?nameOf(r.key):kind==='plots'?names[r.knowledge]||r.group+' '+r.number:item?.name||'#'+r.item
    const group=friends?(r.playable?nameOf(r.playable):t('友好度','Friendship')):r.group
    const category=friends&&r.playable?t('羁绊','Bond'):r.category
    const subtitle=[group,category,'#'+r.key].filter(Boolean).join(' · ')
    const related=box?r.knowledge.map(id=>[names[id]!==name&&names[id],'#'+id].filter(Boolean).join(' ')).join(' / '):''
    const haystack=[name,item?.zh,item?.code,r.item,subtitle,related].join(' ').toLowerCase()
    return {...r,item,group,name,subtitle,related,haystack}
  })
  const available=r=>!data.note&&(friends?r.editable:
    box?!r.elsewhere&&(!r.quest||data.canMove)&&(!r.done||filter.learn&&!r.learned):!r.done)
  const groups=[...new Set(rows.map(r=>r.group))]
  if(!groups.includes(filter.group))filter.group=''
  const done=rows.filter(r=>r.done).length
  const bonds=rows.filter(r=>r.playable).length
  const progress=friends?t(`${rows.length-bonds} 人 · ${bonds} 项羁绊`,`${rows.length-bonds} NPCs · ${bonds} bonds`):`${done} / ${rows.length}`
  const info=[data.note,box&&!data.canMove&&t('请先在游戏中阅读一份文件并保存，之后才能收藏任务文件。','Read a document in game and save before collecting quest documents.')].filter(Boolean)
  body.innerHTML=`<div class="dlc-title"><h2>${icon(symbol,23)}${title}</h2><span>${progress}</span>
    ${friends?'':`<progress value="${done}" max="${rows.length||1}"></progress>`}</div>
    <p class="dlc-intro">${esc(help)}</p>
    ${info.length?`<p class="dlc-alert">${esc(info.join(' '))}</p>`:''}
    <div class="dlc-tools">
      <input type="search" placeholder="${t('搜索名称或编号','Search name or ID')}" value="${esc(filter.text)}" aria-label="${t('搜索','Search')}">
      <select class="dlc-group" aria-label="${t('分类','Category')}">
        <option value="">${t('全部分类','All groups')}</option>
        ${groups.map(g=>`<option ${filter.group===g?'selected':''}>${esc(g)}</option>`).join('')}
      </select>
      <select class="dlc-status" aria-label="${t('状态','Status')}">
        <option value="">${t('全部状态','All states')}</option>
        <option value="open">${t('可编辑','Editable')}</option>
        <option value="closed">${friends?t('只读','Read-only'):t('已完成','Completed')}</option>
      </select>
    </div>
    <div class="dlc-cards"></div>
    <div class="dlc-actions"><small></small>
      ${box?`<label><input type="checkbox" ${filter.learn?'checked':''}>${t('同时习得关联知识','Also learn linked knowledge')}</label>`:''}
      ${friends?'':'<button class="primary"></button>'}
    </div>`
  const list=$('.dlc-cards',body),batch=$('.dlc-actions button',body)
  const status=r=>{
    if(friends)return !r.editable?t('只读','Read-only'):r.sync?t('待同步','Sync needed'):''
    if(kind==='plots'){
      if(!r.done)return t('未激活','Inactive')
      const type={Small:t('小型','Compact'),Medium:t('中型','Standard'),Large:t('大型','Spacious'),Free:t('自由建造','Custom')}
      return [type[r.house]||t('已激活','Active'),t(`摆放 ${r.placed} 件`,`${r.placed} placed`)].join(' · ')
    }
    if(!box)return r.done?t('已登记','Registered'):t('未登记','Unregistered')
    if(r.elsewhere)return t('已在其他物品栏','In another bag')
    const held=r.done?t('已收藏','Collected'):t('未收藏','Missing')
    return r.related?held+' · '+(r.learned?t('已习得','Learned'):t('未习得','Unlearned')):held
  }
  async function apply(chosen){
    const keys=chosen.map(r=>r.key)
    const learn=box&&filter.learn
    const action=learn?t('收藏并习得','Collect and learn'):verb
    const label=action+' · '+(keys.length===1?chosen[0].name:`${title} × ${keys.length}`)
    const note=learn?help+t(' 此操作也会补学已收藏文件的知识。',' This also learns missing knowledge from collected documents.'):help
    if((kind==='plots'||box||keys.length>1)&&!await confirmBox(label,note,action))return
    await change('editDlcProgress',{kind,keys,learn},label)
  }
  function card(r,index){
    const can=available(r)
    const button=can?`<button data-index="${index}">${box&&r.done?t('习得','Learn'):verb}</button>`:''
    return `<div class="dlc-card ${r.done?'dlc-done':''}">
      <i>${art(r.item,symbol)}</i>
      <div><strong>${esc(r.name)}</strong><small>${esc(r.subtitle)}</small>
        ${r.related?`<small>${icon('book-open',13)} ${esc(r.related)}</small>`:''}
        <span>${r.done?icon('circle-check',13):''}${esc(status(r))}</span>
      </div>
      ${friends?`<form data-index="${index}">
          <input type="number" required min="${r.playable?r.value:0}" max="100" step="1" value="${r.value??''}" aria-label="${esc(r.name+' · '+r.group)}" ${can?'':'disabled'}>
          <button ${can&&r.sync?'':'disabled'}>${verb}</button>
        </form>`:button}
    </div>`
  }
  function draw(){
    const query=filter.text.trim().toLowerCase()
    const shown=rows.filter(r=>(!query||r.haystack.includes(query))&&(!filter.group||filter.group===r.group)&&
      (!filter.status||(filter.status==='open'?available(r):friends?!r.editable:r.done)))
    list.innerHTML=shown.map(card).join('')||`<p class="dlc-none">${data.note?esc(data.note):t('没有匹配的记录。','No matching entries.')}</p>`
    list.scrollTop=scroll
    $('.dlc-actions small',body).textContent=t(`显示 ${shown.length} 项`,`${shown.length} shown`)
    if(batch){
      const chosen=shown.filter(available)
      batch.disabled=!chosen.length
      batch.textContent=(box&&filter.learn?t('收藏并习得','Collect and learn'):verb)+t('筛选结果',' all shown')+' · '+chosen.length
      batch.onclick=()=>apply(chosen)
    }
    list.querySelectorAll('button[data-index]').forEach(b=>b.onclick=()=>apply([shown[b.dataset.index]]))
    list.querySelectorAll('form').forEach(form=>{
      const row=shown[form.dataset.index],input=$('input',form)
      if(!row.editable)return
      form.oninput=()=>$('button',form).disabled=!input.validity.valid||(!row.sync&&input.valueAsNumber===row.value)
      form.onsubmit=async event=>{
        event.preventDefault()
        const value=input.valueAsNumber
        await change('editDlcProgress',{kind,key:row.key,playable:row.playable,value},
          `${row.name} · ${row.group} ${row.value} → ${value}`)
      }
    })
  }
  const update=(field,value)=>{filter[field]=value;scroll=0;draw()}
  $('input[type=search]',body).oninput=e=>update('text',e.target.value)
  $('.dlc-group',body).onchange=e=>update('group',e.target.value)
  $('.dlc-status',body).onchange=e=>update('status',e.target.value)
  if(box)$('input[type=checkbox]',body).onchange=e=>update('learn',e.target.checked)
  list.onscroll=()=>{if(list.isConnected)scroll=list.scrollTop}
  draw()
}

export async function dlcProgress(root){
  if(file!==state.doc.file.path){file=state.doc.file.path;section='plots';reset()}
  root.className='pane dlc-progress'
  root.innerHTML=`<aside>
    <h2>${t('未知征途','Charting the Unknown')}</h2>
    <p>${t('扩展内容 · 生活进度','DLC · Life progress')}</p>
    ${Object.entries(pages()).map(([id,[symbol,name]])=>`<button data-page="${id}">${icon(symbol,18)}${name}</button>`).join('')}
    <hr>
    <p>${t('营业中的设施可在「领地 → 产业与知名度」编辑。建议将进度修改保存至新槽位。','Edit active businesses under Territory → Estates & renown. Save progress changes to a new slot.')}</p>
  </aside><section></section>`
  const body=$('section',root)
  let request=0
  async function load(kind){
    const token=++request
    if(section!==kind){section=kind;reset()}
    root.querySelectorAll('[data-page]').forEach(b=>b.classList.toggle('active',kind===b.dataset.page))
    body.textContent=t('正在读取…','Loading…')
    try{
      const result=await Promise.all([api('dlcProgress',{kind}),
        ['furniture','collection'].includes(kind)&&json('items'),
        ['plots','collection'].includes(kind)&&json('knowledge'),
        kind==='friends'&&json('characters')])
      if(token===request&&body.isConnected)render(body,kind,...result)
    }catch(error){if(token===request)body.textContent=error.message}
  }
  root.querySelectorAll('[data-page]').forEach(b=>b.onclick=()=>load(b.dataset.page))
  await load(section)
}
