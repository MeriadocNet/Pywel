import { $, esc, icon, change, confirmBox } from './app.js'
import { t } from './i18n.js'

// The links describe ingredients used in crafting. Knowledge entries can
// also be learned independently, e.g. by reading an acquired blueprint.
export function kukuTree(root,rows,initial,names,groups,items,select){
  const pot=rows[0], branches=rows.filter(r=>r.parent===pot.key)
  const children=r=>rows.filter(p=>p.parent===r.key)
  const path=r=>r.parent?[...path(rows.find(p=>p.key===r.parent)),r]:[r]
  const count=entries=>entries.filter(p=>p.learned).length
  const name=r=>names[r.key]||'#'+r.key
  const short=r=>name(r).replace(/^(制作方法\s*[IVX]+\s*[：:]|Blueprint\s+[IVX]+\s*:)\s*/i,'')
  const group=r=>groups[r.group]?.name||'#'+r.group
  const series=t('嘟嘟鸟系列','Kuku Series')
  const itemArt=r=>{
    const src=items[r.item]?.icon
    return /^catalog\/icons\/\d+\.webp$/.test(src)?
      `<img src="https://catalog.pywel.local/${src.slice(8)}" alt="" draggable="false">`:icon('settings-2',25)
  }
  let current=initial, branch=path(current)[1]||branches[0]
  const section=r=>[r,...children(r)]
  function tile(r,style){
    const list=section(r)
    return `<button class="kk-tile ${style} ${r.learned?'lit':''} ${r===branch?'branch':''}"
      aria-pressed="${r===current}" data-project="${r.key}" title="${esc(name(r))}">
      <i>${itemArt(r)}${r.learned?`<b>${icon('check',12)}</b>`:''}</i>
      <span>${esc(short(r))}${style==='base'?`<small>${count(list)} / ${list.length}</small>`:''}</span></button>`
  }
  const action=(op,text,disabled,primary=false)=>`<button data-kuku="${op}" class="${primary?'primary':''}" ${disabled?'disabled':''}>${text}</button>`
  function render(){
    const scroll=$('.rs-view',root)?.scrollTop||0, trail=path(current), leaves=children(branch)
    const branchRows=section(branch), learned=count(rows), done=count(branchRows)
    const description=current.description||items[current.item]?.description||''
    root.innerHTML=`<section class="rs-main">
      <header><h2>${icon('bird',22)}${series}</h2><span>${learned} / ${rows.length}</span>
        <div>${action('all',t('全部习得','Learn all'),learned===rows.length)}
        ${action('clear',t('重置本树','Reset tree'),!learned)}</div></header>
      <div class="rs-view kk-view">
        <div class="kk-root">${tile(pot,'pot')}</div>
        <div class="kk-bases">${branches.map(p=>tile(p,'base')).join('')}</div>
        <div class="kk-panel">
          <div class="kk-batch"><h3>${esc(short(branch))} · ${done}/${branchRows.length}</h3>
            ${action('learnBranch',t('习得分支','Learn branch'),done===branchRows.length&&pot.learned)}
            ${action('reset',t('重置分支','Reset branch'),!done)}
          </div>
          <div class="kk-leaves">${leaves.map(p=>tile(p,'leaf')).join('')}</div>
        </div>
      </div>
      <footer><span><i></i>${t('未习得','Unlearned')}</span><span><i class="lit"></i>${t('已习得','Learned')}</span>
        <span>${t('选择上方的基础物品展开制作分支。','Select a base item to view its crafting branch.')}</span>
      </footer>
    </section>
    <aside class="rs-detail">
      <p class="rs-kicker">${esc(group(current))} · #${current.key}</p>
      <h2>${esc(name(current))}</h2>
      <strong class="${current.learned?'lit':''}">${icon(current.learned?'circle-check':'circle',15)}${current.learned?t('已习得','Learned'):t('未习得','Unlearned')}</strong>
      <p class="rs-desc">${esc(description)}</p>
      <h4>${t('制作材料路径','Crafting path')}</h4>
      <div class="rs-trail">${trail.map(p=>`<button data-jump="${p.key}">${icon(p.learned?'check':'circle',13)}${esc(short(p))}</button>`).join('')}</div>
      <div class="rs-actions">
        ${current.learned?action('forgetOne',t('只遗忘此项','Forget this entry'),false):
          action('learnOne',t('只习得此项','Learn this entry'),false,true)}
        ${current===pot?'':action('learn',t('习得整条路径','Learn crafting path'),trail.every(p=>p.learned))}
        <p>${t('连线表示制作时的材料关系。可单独修改知识。习得分支会包含铁锅，重置分支保留铁锅。操作不会发放物品、消耗材料或推进任务。',
          'Links show crafting ingredients. You can edit each entry independently. Learning a branch includes the pot. Resetting a branch keeps it. Items, materials and quests stay unchanged.')}</p>
      </div>
    </aside>`
    $('.rs-view',root).scrollTop=scroll
    root.querySelectorAll('[data-project],[data-jump]').forEach(b=>b.onclick=()=>{
      current=rows.find(p=>p.key===+(b.dataset.project||b.dataset.jump))
      branch=path(current)[1]||branch
      select(current.key)
      render()
      $('.kk-tile[aria-pressed=true]',root).scrollIntoView({block:'nearest',inline:'nearest'})
    })
    root.querySelectorAll('[data-kuku]').forEach(b=>b.onclick=async()=>{
      const op=b.dataset.kuku, full=op==='all'||op==='clear', sub=op==='learnBranch'||op==='reset'
      const forget=['forgetOne','clear','reset'].includes(op)
      const target=full?null:sub?branch:current
      const list=full?rows:sub?(forget?branchRows:[pot,...branchRows]):op==='learn'?trail:[current]
      const affected=list.filter(r=>r.learned===forget)
      if(!affected.length)return
      const title=b.textContent+' · '+(target?short(target):series)
      if(forget||list.length>1){
        const body=affected.map(short).join(t('、',', '))
        const message=t(`将${forget?'遗忘':'习得'} ${affected.length} 项知识。${body}`,`${forget?'Forget':'Learn'} ${affected.length} entries? ${body}`)
        if(!await confirmBox(title,message))return
      }
      const action=full?(forget?'reset':'learn'):op
      await change('editResearch',{node:145,key:target?.key||0,action},title)
    })
  }
  render()
}
