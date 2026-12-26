import { $, api, change, confirmBox, dialog, esc, icon } from './app.js'
import { t } from './i18n.js'

// Topic arrays belong to an NPC template, even if there are several friendly
// field instances of that NPC. Never expose a writable index for a blank slot.
export async function editTopics(row,names,tree){
  const {keys,supported}=row.topics
  const levels=await api('knowledge')
  const title=t('知识分享话题','Knowledge topics')+' · '+row.name+' #'+row.key
  const name=k=>names[k]||'#'+k
  const visible=k=>!!k&&Object.hasOwn(tree.paths,k)
  const trail=k=>(tree.paths[k]||[]).map(i=>tree.groups[i].name).join(' › ')
  const missing=keys.filter(k=>visible(k)&&!levels[k])
  const note=t('同一 NPC 编号的所有场景个体共用这张表。修改候选话题不会改变好感度、对话进度或刷新时间。游戏刷新时可能重新生成话题。',
    'All instances of this NPC share these topics. Replacing one keeps friendship, dialogue progress and refresh time intact. The game may refresh the list.')
  const learned=k=>levels[k]?t('已习得','Learned'):t('未习得','Unlearned')
  function tag(k,i){
    const id=String(i+1).padStart(2,'0')
    const text=k==null?t('其他版本或未知条目','Other version or unknown'):!k?t('空位','Empty'):name(k)
    return `<button type="button" data-topic="${i}" ${visible(k)&&supported?'':'disabled'} title="${esc(text)}">
      <small>${id}</small><span>${esc(text)}${visible(k)?`<small>#${k} · ${learned(k)}</small>`:''}</span>
      ${visible(k)&&supported?icon('pencil',13):''}</button>`
  }
  const options=[['',t('关闭','Close')]]
  if(missing.length)options.push(['learn',t('习得缺少的知识','Learn missing')+' · '+missing.length])
  while(true){
    const pick=dialog(title,`<div class="nr-topics"><p>${note}</p>
      <div class="nr-topic-grid">${keys.map(tag).join('')}</div>
      <small>${supported?t('选择一个已有话题进行替换。空位和未识别的记录会保留。','Select an occupied topic to replace it. Empty and unknown slots are preserved.'):
        t('当前存档的话题结构不支持替换。','The layout of this topic list is read-only.')}</small></div>`,options,'book-open')
    for(const b of document.querySelectorAll('#modal [data-topic]'))b.onclick=()=>$('#modal').close(b.dataset.topic)
    const answer=await pick
    if(!answer)return
    if(answer==='learn'){
      if(!await confirmBox(title,t('将习得下列可见的图鉴知识，保留当前话题列表。','Learn these visible journal entries without changing the topic list.')+'\n'+
        missing.map(name).join(' · '),t('习得','Learn')))continue
      return change('knowledgeSelection',{group:0,keys:missing,action:'learn',hidden:false,dlcOnly:false},
        title+' · '+t('习得','Learn')+' × '+missing.length)
    }
    const slot=Number(answer),previous=keys[slot]
    if(!supported||!visible(previous))return
    const choices=Object.keys(tree.paths).map(Number).filter(k=>!keys.includes(k))
      .map(k=>({key:k,text:[k,name(k),trail(k)].join(' ').normalize('NFKC').toLowerCase()}))
      .sort((a,b)=>Number(!!levels[b.key])-Number(!!levels[a.key]))
    const choose=dialog(t('替换话题','Replace topic')+' '+(slot+1)+' · '+name(previous),
      `<div class="nr-topics"><p>${t('选择图鉴中的知识。已在话题列表中的条目会自动排除。',
        'Choose an entry in the journal. Existing topics are excluded.')}</p>
        <div class="nr-topic-filter"><input type="search" placeholder="${t('名称、分类或 #编号','Name, group or #ID')}">
        <label><input type="checkbox" checked>${t('仅已习得','Learned only')}</label></div>
        <div class="nr-topic-choices"></div><div class="nr-topic-pages"></div></div>`,
      [['',t('取消','Cancel')],['back',t('返回','Back')]],'book-open')
    const search=$('#modal input[type=search]'),only=$('#modal input[type=checkbox]')
    const list=$('#modal .nr-topic-choices'),pages=$('#modal .nr-topic-pages')
    let page=0
    function draw(){
      const terms=search.value.trim().normalize('NFKC').toLowerCase().split(/\s+/)
      const results=choices.filter(r=>(!only.checked||levels[r.key])&&
        terms.every(q=>/^#\d+$/.test(q)?r.key===Number(q.slice(1)):r.text.includes(q)))
      const max=Math.max(1,Math.ceil(results.length/40))
      page=Math.min(Math.max(0,page),max-1)
      list.innerHTML=results.slice(page*40,(page+1)*40).map(({key:k})=>`<button data-replace="${k}">
        <span>${esc(name(k))}<small>${esc(trail(k))}</small></span><small>#${k} · ${learned(k)}</small></button>`).join('')||
        `<p>${t('没有匹配的知识。','No matching entries.')}</p>`
      list.scrollTop=0
      pages.innerHTML=`<small>${results.length} · ${page+1} / ${max}</small>
        <button data-step="-1" ${page?'':'disabled'}>${t('上一页','Previous')}</button>
        <button data-step="1" ${page+1>=max?'disabled':''}>${t('下一页','Next')}</button>`
    }
    search.oninput=only.onchange=()=>{page=0;draw()}
    pages.onclick=e=>{const b=e.target.closest('[data-step]');if(b&&!b.disabled){page+=+b.dataset.step;draw()}}
    list.onclick=e=>{const b=e.target.closest('[data-replace]');if(b)$('#modal').close(b.dataset.replace)}
    draw();search.focus()
    const result=await choose
    if(!result)return
    if(result==='back')continue
    const replacement=Number(result)
    if(!choices.some(r=>r.key===replacement))return
    const summary=`${slot+1} · ${name(previous)} #${previous} → ${name(replacement)} #${replacement}`
    if(!await confirmBox(title,summary+'\n\n'+note+'\n'+t('此功能为实验性功能，建议另存新槽位。','Experimental. Save to a new slot.'),t('替换话题','Replace topic')))continue
    return change('relationshipTopic',{key:row.key,slot,previous,replacement},title+' · '+summary)
  }
}
