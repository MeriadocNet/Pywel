import { confirmRisk, riskReason } from './item-risk.js'
import { $, api, confirmBox, dialog, esc, icon, state } from './app.js'
import { t, locale } from './i18n.js'
import { itemQuery } from './item-search.js'
import { slotName } from './slots.js'

const format = value => Number(value).toLocaleString(locale())
// The game serializes local wall time as epoch seconds, like the slot picker.
const stamp = seconds => seconds ? new Date(seconds*1000).toISOString().slice(0,19).replace('T',' ') : ''

export async function recover({byKey,name,art}) {
  const title = t('找回物品','Recover items')
  const result = dialog(title,`<div class="rc">
    <div class="rc-source"><label for="rc-source">${t('对照存档','Compare with')}</label>
      <select id="rc-source" disabled></select>
      <button class="rc-refresh" disabled>${icon('rotate-ccw',15)}${t('重新扫描','Rescan')}</button></div>
    <div class="rc-report" aria-live="polite"></div>
    <div class="rc-body"><section>
      <label class="rc-search">${icon('search',16)}<input type="search" placeholder="${t('物品、镶嵌物或 #编号','Item, Abyss Gear or #ID')}" aria-label="${t('搜索记录','Search records')}"></label>
      <div class="rc-filters"></div><div class="rc-list"></div>
    </section><section class="rc-detail"></section></div>
    <small>${t('消耗、出售或不同周目也会造成差异。请核对后再恢复。更改先记入操作记录，写入存档前可撤销。',
      'Consumption, sales or different playthroughs may explain a difference. Review first. Edits stay pending until you save.')}</small>
  </div>`,[['',t('关闭','Close')],['apply',t('找回所选物品','Recover selected'),'primary']],'history')
  const root=$('#modal .rc'), el=s=>$(s,root), apply=$('#modal [data-close=apply]')
  const source=el('#rc-source'), refresh=el('.rc-refresh'), filter=el('.rc-filters')
  const list=el('.rc-list'), detail=el('.rc-detail'), search=el('.rc-search input'), report=el('.rc-report')
  const types={
    sockets:t('镶嵌记录','Socket history'), notice:t('获得通知','Item notice'), external:t('外部日志','External log'),
    minus:t('物品扣减','Item deduction'), lost:t('失物记录','Lost item'), sold:t('商人回购','Buyback'),
    difference:t('持有量减少','Quantity decreased')
  }
  const reasons={
    present:t('当前已持有，未发现可核实的缺口。','Already held. No verified shortfall.'),
    protected:t('插槽已占用、数量不足以核对或当前模式不支持。不会覆盖现有镶嵌。','Occupied slots, incompatible items or inconclusive counts. Existing gear is preserved.'),
    sold:t('有商人回购记录，请先在游戏内核对。','Check merchant buyback in game first.'),
    restricted:t('物品受当前模式或写入规则限制，仅供核对。','This item is restricted by content mode or inventory rules.'),
    unverified:t('记录不足以确认缺少数量。可改选较早的对照存档。','Not enough evidence to identify a missing quantity. Try an earlier save.')
  }
  const sourceLabel = s => (s.kind==='reward'?t('特典保护','Reward Guard'):s.kind==='slot'?slotName({name:s.slot}):t('本槽备份','Slot backup'))+' · '+s.date
  const category=r=>!r.max?'view':r.kind==='difference'?'diff':'log'
  const tabs=[['all',t('全部','All')],['log',t('日志','Logs')],['diff',t('差异','Changes')],['view',t('仅查看','View only')]]
  let rows=[], current, tab='all', loading=false, selection
  function pick(r) {
    current=r
    apply.disabled=true
    selection=null
    detail.scrollTop=0
    for (const node of list.querySelectorAll('button')) node.setAttribute('aria-pressed',String(node.dataset.entry===r?.id))
    if (!r) {
      detail.innerHTML=`<div class="empty">${icon('search',30)}${t('没有匹配的记录','No matching records')}</div>`
      return
    }
    const sockets=r.kind==='sockets'
    const note=sockets ? (r.max?t('只填入与对照存档、通知顺序和持有总量都相符的空槽。','Only empty sockets matching the older gear, log order and total deficit will be filled.'):
      t('日志记录了镶嵌物编号。核对同一件装备的旧存档后才能确认槽位。','The log lists gear IDs. Slot positions require the same equipment instance in an older save.')) :
      r.kind==='difference'?t('数量差异可能来自正常使用。已合计仓库、装备、镶嵌物、伙伴和货舱。','Normal use can reduce counts. Totals include stores, equipment, sockets, companions and cargo.'):
      r.kind==='external'?t('日志可能来自其他存档。请先核对来源。','This log may cover other saves. Verify its origin.'):
      r.kind==='notice'?t('获得通知只证明曾记录此物品。','An item notice alone does not establish a loss.'):
      t('请确认物品并未被主动消耗或转移。','Check that the item was not consumed or transferred.')
    const socketName=k=>k?esc(name(k)):t('空','Empty')
    const preview = sockets ? `<div class="rc-gems">${(r.after || r.gems).map((key,i)=>{
      const changed=r.max && r.before[i]!==key
      return `<div class="${changed?'rc-fill':''}"><em>${i+1}</em>${key?art(key,25):icon('circle',18)}
        <span>${changed?socketName(r.before[i])+' → ':''}${socketName(key)}</span></div>`
    }).join('')}</div>`:''
    const modes={removed:t('移除','Removed'),discarded:t('丢弃','Discarded'),deleted:t('删除','Deleted'),lost:t('丢失','Lost')}
    const info=[stamp(r.time),r.events>0?t(`${r.events} 条记录`,`${r.events} entries`):'',r.host?'ID '+r.host:''].filter(Boolean)
    const previewLabel = r.after ? t('插槽预览','Socket preview') : t('日志中的镶嵌物 · 按记录顺序','Gear listed in log order')
    detail.innerHTML=`<header>${art(r.key,48)}<div><small>${types[r.kind]} · #${r.key}</small><h3>${esc(name(r.key))}</h3></div></header>
      ${info.length?`<small>${esc(info.join(' · '))}</small>`:''}
      ${r.file?`<small>${esc(r.file)} · ${t('行','Line')} ${r.line} · ${modes[r.event]||''}</small>`:''}
      ${sockets?`<h4>${previewLabel}</h4>${preview}`:`<div class="rc-numbers">
        <span>${t('对照','Reference')}<b>${r.earlier==null?'—':format(r.earlier)}</b></span>
        <span>${t('现有','Current')}<b>${format(r.owned)}</b></span>
        <span>${t('回购','Buyback')}<b>${format(r.sold)}</b></span>
        <span>${t('可找回','Recover')}<b>${format(r.max)}</b></span></div>`}
      ${r.max && !sockets?`<div class="rc-target"><label>${t('找回至','Destination')}
        <select><option value="2">${t('随身背包','Inventory')}</option>
        ${state.doc.storageAvailable?`<option value="8">${t('个人仓库','Personal Storage')}</option>`:''}</select></label>
        <label>${t('数量','Quantity')}<input type="number" min="1" max="${r.max}" step="1" value="${r.max}" required></label></div>`:''}
      <p>${note}</p>
      ${r.assumed?`<p class="rc-warning">${t('日志未提供原数量。确认丢失后最多补发 1 件。','The log does not give a quantity. Only one item can be replaced after confirmation.')}</p>`:''}
      ${r.gear?`<p>${t('将新建装备，保留可读取的强化、耐久、锋利度、锁定和开放槽数。染色及镶嵌物不随装备复制。',
        'Creates new gear with supported refinement, durability, sharpness, lock state and unlocked slots. Dyes and inserted gear are omitted.')}</p>`:''}
      ${!r.max?`<p class="rc-warning">${reasons[r.status]}</p>`:''}`
    apply.textContent=sockets?t('恢复原镶嵌','Restore sockets'):t('找回所选物品','Recover selected')
    if (!r.max) return
    const input=$('input',detail), bag=$('select',detail)
    function sync() {
      apply.disabled=loading || !!input && !input.validity.valid
      selection=apply.disabled ? null : {candidate:r.id,key:r.key,value:input?.valueAsNumber??r.max,bag:Number(bag?.value??0)}
    }
    if (input) input.oninput=bag.onchange=sync
    sync()
  }
  function draw() {
    if (loading) return
    const match=itemQuery(search.value)
    const found=rows.filter(r=>[r.key,...(r.gems||[])].some(key=>match({key},byKey.get(key))))
    const visible=which=>found.filter(r=>which==='all'||category(r)===which)
    filter.innerHTML=tabs.map(([id,label])=>`<button data-rc="${id}" aria-pressed="${tab===id}">${label} ${visible(id).length}</button>`).join('')
    const shown=visible(tab)
    list.innerHTML=shown.map(r=>`<button data-entry="${r.id}">${art(r.key,34)}<span>${esc(name(r.key))}
      <small>${types[r.kind]} · #${r.key}</small></span><b>${r.max?'+'+format(r.max):icon('lock',14)}</b></button>`).join('') ||
      `<div class="empty">${t('没有记录','No records')}</div>`
    list.scrollTop=0
    pick(shown[0])
  }
  async function scan(value='') {
    loading=apply.disabled=refresh.disabled=source.disabled=search.disabled=true
    rows=[]
    selection=null
    report.textContent=t('正在核对游戏通知、外部日志和本机存档…','Checking notifications, local logs and saves…')
    filter.replaceChildren()
    list.replaceChildren()
    detail.replaceChildren()
    try {
      const data=await api('recovery',{source:value})
      if (!root.isConnected) return
      const chosen=data.sources.find(s=>s.id===data.selected)
      const choices=[['',t('自动匹配','Automatic')+(chosen&&!value?' · '+sourceLabel(chosen):'')],
        ['none',t('仅查看日志','Logs only')], ...data.sources.map(s=>[s.id,sourceLabel(s)+(s.date>data.currentDate?t(' · 较新',' · Newer'):'')])]
      source.innerHTML=choices.map(([id,label])=>`<option value="${id}">${esc(label)}</option>`).join('')
      source.value=value
      report.textContent=[t(`存档记录 ${data.entries} 条`,`${data.entries} save entries`),t(`外部日志 ${data.files} 份`,`${data.files} log files`),
        t(`对照 ${data.scanned} 份`,`${data.scanned} compared`),
        data.unresolved&&t(`${data.unresolved} 条移除记录无法识别`,`${data.unresolved} unidentifiable removals`),
        data.skipped&&t(`跳过 ${data.skipped} 份存档`,`${data.skipped} saves skipped`),
        data.truncated&&t('部分日志未读完','Some logs skipped')].filter(Boolean).join('　·　')
      rows=data.rows
      tab='all'
      loading=false
      draw()
    } catch(error) {
      report.textContent=error.message
      source.value=''
    } finally {
      loading=refresh.disabled=source.disabled=search.disabled=false
    }
  }
  source.onchange=refresh.onclick=()=>scan(source.value)
  search.oninput=draw
  filter.onclick=e=>{if(e.target.dataset.rc){tab=e.target.dataset.rc;draw()}}
  list.onclick=e=>{const node=e.target.closest('[data-entry]');if(node)pick(rows.find(r=>r.id===node.dataset.entry))}
  scan()
  if (await result!=='apply' || !selection) return
  const target=selection.bag===0?t('原装备空槽','Original empty sockets'):selection.bag===8?t('个人仓库','Personal Storage'):t('随身背包','Inventory')
  const action=apply.textContent
  const label=`${action} · ${name(selection.key)} × ${selection.value}`
  const message=[name(selection.key)+' × '+selection.value+' → '+target,
    current.kind==='difference'?t('仅检测到持有量减少，可能是正常消耗。','This is a quantity difference only. Normal use is possible.'):
    current.kind==='sockets'?t('保留其他插槽及装备属性。','Other sockets and equipment stats stay unchanged.'):
    t('请确认对应物品已丢失。','Confirm that these items were lost.'),
    t('本次找回记为一次操作。','Recovery counts as one undoable action.')].join('\n')
  const row = byKey.get(selection.key), warning = selection.bag && riskReason(row)
  const accepted = warning ? await confirmRisk(row,name(selection.key),selection.value,target,
    warning+'\n'+message.slice(message.indexOf('\n')+1)) : await confirmBox(title,message,action)
  if (accepted) return {data:selection,label}
}
