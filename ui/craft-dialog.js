import { $, api, change, dialog, esc, icon, json, openTab, state } from './app.js'
import { locale, t } from './i18n.js'
import { itemImageUrl } from './item-image.js'
import { defaultMaterials, planMaterials } from './material-plan.js'

export async function craftDialog(key,title){
  const modal=$('#modal'), doc=state.doc, tab=state.tab, lang=locale()
  const active=()=>!modal.open&&state.doc===doc&&state.tab===tab&&locale()===lang
  const manual=(await json('craft-manuals'))[key]
  if(!active())return
  const description=t(manual?.description,manual?.descriptionEn)||manual?.description||manual?.descriptionEn||
    t('暂无手册说明。','No manual text available.')
  const options=manual?.options
  if(!options?.length)return dialog(title,`<p class="craft-read">${esc(description)}</p>`,
    [['',t('关闭','Close')]],'book-open')

  const [items,inventory]=await Promise.all([json('items'),api('inventory')])
  if(!active())return
  const name=id=>items[id]?.name||'#'+id
  const number=new Intl.NumberFormat(lang).format
  const variants=options.map(r=>{
    const product=items[r.item]?.name||title
    const first=r.inputs[0]
    const detail=options.some(other=>other!==r&&other.item===r.item)
      ? ` · ${name(first.choices[0])} × ${first.quantity}` : ''
    return `<option value="${esc(r.recipeId)}">${esc(product+detail)} · #${esc(r.recipeId)}</option>`
  }).join('')
  const body=`<div class="craft-work">
    <div class="craft-scroll">
      <div class="craft-setup">
        <label>${t('配方','Recipe')}<select id="craft-recipe" ${options.length===1?'disabled':''}>${variants}</select></label>
        <label>${t('制作份数','Batches')}<input id="craft-copies" type="number" min="1" max="100" step="1" required value="1" aria-describedby="craft-status"></label>
      </div>
      <div class="craft-choices"></div>
      <table class="craft-table">
        <thead><tr><th scope="col">${t('材料','Material')}</th><th scope="col">${t('背包已有','In bag')}</th>
          <th scope="col">${t('所需','Required')}</th><th scope="col">${t('缺少','Missing')}</th></tr></thead>
        <tbody></tbody><tfoot></tfoot>
      </table>
      <details class="craft-guide"><summary>${t('手册原文','Manual text')}</summary><p>${esc(description)}</p></details>
    </div>
    <div class="craft-status" id="craft-status" role="status"></div>
    <small>${t('只向随身背包添加缺少的材料，不消耗物品，也不制作成品。','Only missing materials are added to Inventory. No items are consumed or crafted.')}</small>
  </div>`
  const add=t('补齐材料','Add missing materials')
  const answer=dialog(title,body,[['',t('取消','Cancel')],['bag',t('前往背包','Open Inventory')],['materials',add,'primary']],'hammer')
  const get=selector=>$(selector,modal)
  const variant=get('#craft-recipe'), count=get('#craft-copies'), groups=get('.craft-choices')
  const apply=get('[data-close="materials"]'), bag=get('[data-close="bag"]'), status=get('.craft-status')
  let recipe,choices
  const validCopies=n=>Number.isInteger(n)&&n>=1&&n<=100
  function showRecipe(selected){
    recipe=selected
    const copies=Number(count.value)
    choices=defaultMaterials(recipe,validCopies(copies)?copies:1,inventory,state.config)
    groups.innerHTML=recipe.inputs.map((input,i)=>{
      if(input.choices.length<2)return ''
      const group=t(input.name,input.en)||t('可选材料','Material choice')
      return `<label>${esc(group)} × ${esc(input.quantity)}
        <select data-craft-choice="${i}">${input.choices.map(id=>
          `<option value="${esc(id)}" ${choices[i]===id?'selected':''}>${esc(name(id))} · #${esc(id)}</option>`).join('')}</select></label>`
    }).join('')
    refresh()
  }
  function refresh(){
    const copies=Number(count.value), valid=validCopies(copies)
    count.setAttribute('aria-invalid',String(!valid))
    const plan=planMaterials(recipe,choices,valid?copies:1,inventory,state.config)
    const show=n=>valid?number(n):'—'
    const sum=field=>plan.rows.reduce((total,row)=>total+BigInt(row[field]),0n)
    get('.craft-table tbody').innerHTML=plan.rows.map(row=>{
      const url=itemImageUrl(items[row.key]?.icon)
      const art=url?`<img alt="" src="${url}" draggable="false">`:icon('package',19)
      return `<tr data-material-key="${esc(row.key)}">
        <th scope="row"><div><i>${art}</i><span>${esc(name(row.key))}<small>#${esc(row.key)}${valid&&row.blocked?
          ` · <b>${t('单独确认','Confirm separately')}</b>`:''}</small></span></div></th>
        <td>${number(row.held)}</td><td>${show(row.required)}</td>
        <td class="${valid?(row.missing?'needed':'ready'):''}">${show(row.missing)}</td></tr>`
    }).join('')
    get('.craft-table tfoot').innerHTML=`<tr><th scope="row">${t('合计','Total')}</th>
      <td>${number(sum('held'))}</td><td>${show(sum('required'))}</td><td>${show(plan.missing)}</td></tr>`
    apply.disabled=!valid||plan.blocked||!plan.missing
    bag.hidden=!valid||!plan.blocked
    status.classList.toggle('warning',!valid||plan.blocked)
    status.classList.toggle('ready',valid&&!plan.missing)
    status.textContent=!valid?t('请输入 1 到 100 之间的整数。','Enter a whole number from 1 to 100.'):
      plan.blocked?t('有风险的材料无法批量补齐。请在背包中按编号查找并逐项确认。','Risky materials require individual confirmation. Look up each marked ID in Inventory.'):
      !plan.missing?t('背包中的材料已齐全。','You have all required materials.'):
      t(`还缺 ${number(plan.missing)} 件材料。`,`Missing materials · ${number(plan.missing)}`)
  }
  variant.onchange=()=>showRecipe(options.find(r=>r.recipeId===Number(variant.value)))
  groups.onchange=({target})=>{
    const i=Number(target.dataset.craftChoice), id=Number(target.value)
    if(!recipe.inputs[i]?.choices.includes(id))return
    choices[i]=id
    refresh()
  }
  count.oninput=refresh
  showRecipe(options[0])
  const action=await answer
  if(state.doc!==doc)return
  if(action==='bag'&&!bag.hidden)return openTab('bag')
  if(action!=='materials'||apply.disabled)return
  const copies=Number(count.value)
  if(!validCopies(copies))return
  const label=`${add} · ${title}${options.length>1?' · #'+recipe.recipeId:''} × ${copies}`
  await change('editProgress',{kind:'materials',key:Number(key),recipeId:Number(recipe.recipeId),choices,copies},label)
}
