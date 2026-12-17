import {change, esc} from './app.js'
import {t} from './i18n.js'

function number(label,name,value,min,max){
  return `<label>${label}<input type="number" name="${name}" required step="1" min="${min}" max="${max}" value="${value}"></label>`
}

function contributionCard(r){
  return `<form class="realm-card">
    <h3>${esc(r.name)}<small>${r.exists?t(`可用 ${r.available}`,`${r.available} available`):t('未记录等级','No level recorded')}</small></h3>
    <div class="realm-fields">
      ${number(t('当前等级','Level'),'level',r.level,r.minLevel,r.maxLevel)}
      ${number(t('历史最高等级','Highest level'),'highest',r.highest,0,r.maxLevel)}
      ${number(t('本级经验','Level EXP'),'xp',r.xp,0,r.maxXp)}
      ${number(t('可用贡献度','Available points'),'available',r.available,0,r.maxAvailable)}
    </div>
    <footer><button type="reset" disabled>${t('还原','Reset')}</button>
      <button class="primary" type="submit" disabled>${t('应用修改','Apply changes')}</button></footer>
  </form>`
}

function bindContribution(form,r){
  const {level,highest}=form.elements
  const fields=['level','highest','xp','available']
  const changed=()=>fields.filter(k=>form.elements[k].valueAsNumber!==r[k])
  const update=()=>{
    highest.min=String(Math.max(0,level.valueAsNumber||0))
    const clean=changed().length===0
    form.querySelector('[type=reset]').disabled=clean
    form.querySelector('[type=submit]').disabled=clean
  }
  form.oninput=event=>{
    // A level increase may set a new best. Spending points does not change the level.
    if(event.target===level && level.validity.valid && level.valueAsNumber>highest.valueAsNumber)
      highest.value=level.value
    update()
  }
  form.onreset=()=>queueMicrotask(update)
  form.onsubmit=event=>{
    event.preventDefault()
    const keys=changed()
    if(!keys.length)return
    const values=Object.fromEntries(keys.map(k=>[k,form.elements[k].valueAsNumber]))
    return change('editRegion',{kind:'contribution',key:r.key,...values},
      t('贡献度 · ','Contribution · ')+r.name)
  }
  update()
}

function bountyCard(r,data){
  const choices=data.crimes.map(c=>`<option value="${c.id}" ${c.id===r.crime?'selected':''}>${esc(c.name)}</option>`).join('')
  const known=data.crimes.some(c=>c.id===r.crime)
  const title=r.active?t('通缉中','Wanted'):t('未被通缉','Clear')
  return `<form class="realm-card">
    <h3>${esc(r.name)}<small>${title}</small></h3>
    <div class="realm-fields">
      <label>${t('罪名','Crime')}<select name="crime" required>
        ${known?'':`<option value="" selected disabled>#${r.crime}</option>`}${choices}
      </select></label>
      ${number(t('赏金','Bounty'),'price',r.price,1,data.maxPrice)}
    </div>
    <footer>
      ${r.active?`<button type="button">${t('解除通缉','Clear bounty')}</button>`:''}
      <button class="primary" type="submit">${r.active?t('更新通缉','Update bounty'):t('设为通缉','Set bounty')}</button>
    </footer>
  </form>`
}

function bindBounty(form,r,data){
  const {crime,price}=form.elements
  const submit=form.querySelector('[type=submit]')
  const update=()=>{ submit.disabled=r.active && Number(crime.value)===r.crime && price.valueAsNumber===r.price }
  const target={kind:'wanted',faction:r.faction}
  let customPrice=r.active
  price.oninput=()=>{ customPrice=true; update() }
  crime.onchange=()=>{
    if(!customPrice)price.value=data.crimes.find(c=>c.id===Number(crime.value)).price
    update()
  }
  if(r.active)form.querySelector('[type=button]').onclick=()=>change('editRegion',
    {...target,active:false},t('解除通缉 · ','Clear bounty · ')+r.name)
  form.onsubmit=event=>{
    event.preventDefault()
    if(submit.disabled)return
    return change('editRegion',{...target,active:true,crime:Number(crime.value),price:price.valueAsNumber},
      (r.active?t('更新通缉 · ','Update bounty · '):t('设为通缉 · ','Set bounty · '))+r.name)
  }
  update()
}

export function regions(root,data,kind){
  const contribution=kind==='contribution'
  const rows=contribution?data.regions:data.wanted
  const note=contribution
    ?t('每级需要 100 点经验。可用贡献度是可消费的余额，与等级分开调整。','Each level takes 100 EXP. Edit your spendable points separately from your level.')
    :t('各地独立通缉。新增通缉时可按罪名预填赏金，也可以自行修改。','Bounties are tracked by region. For a new bounty, pick a crime to fill in its suggested amount or enter your own.')
  root.innerHTML=`<p class="realm-note">${note}</p><div class="realm-grid">${rows.map(r=>contribution?contributionCard(r):bountyCard(r,data)).join('')}</div>`
  root.querySelectorAll('form.realm-card').forEach((form,i)=>{
    if(contribution)bindContribution(form,rows[i])
    else bindBounty(form,rows[i],data)
  })
}
