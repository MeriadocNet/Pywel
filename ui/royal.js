import { api, change, esc, icon, json } from './app.js'
import { t } from './i18n.js'

function card(post,requirement) {
  const linked = post.quest || post.mission
  const status = t('供货状态', 'Trading status')
  const heading = `<h3>${esc(post.name)}<small class="royal-state" data-open="${post.open}">${post.open ? t('已开启','Open') : t('已关闭','Closed')}</small></h3>${requirement}`
  const tasks = linked ? `<p class="realm-note royal-tasks">
    ${post.quest ? `<span data-link="quests">${t('任务','Quest')} #${post.quest}</span>` : ''}
    ${post.mission ? `<span data-link="missions">${t('目标','Objective')} #${post.mission}</span>` : ''}
  </p>` : ''
  if (!post.editable) return `<form class="realm-card royal-post">${heading}${tasks}
    <p class="realm-note">${t('当前供货记录无法安全修改。','This order is read-only.')}
    ${post.item ? `${t('商品','Goods')} #${post.item} · ${t('剩余','Remaining')} ${post.count}` : ''}</p></form>`
  return `<form class="realm-card royal-post">${heading}${tasks}
    <div class="realm-fields">
      <label class="wide">${t('供货商品','Trade goods')}
        <span class="royal-choice"><span class="royal-icon" aria-hidden="true"></span>
          <select name="goods" ${linked ? 'disabled' : ''}>
            ${linked ? '' : `<option value="0">${t('未设置商品','No goods selected')}</option>`}
            ${post.goods.map(g => `<option value="${g.key}" ${post.item === g.key ? 'selected' : ''}>${esc(g.name)}</option>`).join('')}
          </select>
        </span>
      </label>
      <label>${status}<select name="availability">
        <option value="0">${t('关闭','Closed')}</option>
        <option value="1" ${post.open ? 'selected' : ''}>${t('开启','Open')}</option>
      </select></label>
      <label>${t('剩余可供数量','Remaining quota')}
        <input type="number" name="quota" min="0" step="1" required value="${post.count}">
      </label>
    </div>
    <footer>
      <div class="royal-presets"></div>
      <button type="submit" class="primary" disabled>${t('应用','Apply')}</button>
    </footer>
  </form>`
}

function connect(form, post) {
  for (const span of form.querySelectorAll('[data-link]')) {
    const table = span.dataset.link
    const key = table === 'quests' ? post.quest : post.mission
    json(table).then(rows => {
      if (rows[key]?.name) span.textContent += ` · ${rows[key].name}`
    }).catch(() => {}) // Keep the saved ID when the optional title is unavailable.
  }
  if (!post.editable) return
  const {goods, availability, quota} = form.elements
  const presets = form.querySelector('.royal-presets')
  const apply = form.querySelector('button[type=submit]')
  const art = form.querySelector('.royal-icon')
  const selected = () => post.goods.find(g => g.key === Number(goods.value))

  function validate() {
    const open = availability.value === '1'
    const changed = post.open !== open || post.item !== Number(goods.value) || post.count !== quota.valueAsNumber
    apply.disabled = !changed || !quota.validity.valid || (open && !selected())
    for (const button of presets.querySelectorAll('button'))
      button.setAttribute('aria-pressed',String(quota.valueAsNumber === Number(button.value)))
  }

  function update(initial) {
    const good = selected()
    art.innerHTML = icon('package',20)
    if (good) {
      const img = document.createElement('img')
      img.alt = ''
      img.draggable = false
      img.onload = () => { if (selected() === good) art.replaceChildren(img) }
      img.src = `https://catalog.pywel.local/icons/${good.key}.webp`
    }
    quota.max = String(good?.max ?? 0)
    availability.disabled = quota.disabled = !good
    if (!initial) {
      quota.value = String(good?.key === post.item ? post.count : good?.max ?? 0)
      availability.value = good ? '1' : '0'
    }
    presets.innerHTML = good ? good.amounts.map(n => `<button type="button" value="${n}"
      aria-label="${t(`将剩余可供数量设为 ${n}`,`Set remaining quota to ${n}`)}">${n}</button>`).join('')
      : `<span>${t('请先选择商品','Select goods first')}</span>`
    validate()
  }
  goods.onchange = () => update(false)
  availability.onchange = quota.oninput = validate
  presets.onclick = e => {
    const button = e.target.closest('button')
    if (!button) return
    quota.value = button.value
    validate()
  }
  form.onsubmit = async event => {
    event.preventDefault()
    if (apply.disabled || !form.reportValidity()) return
    apply.disabled = true
    const args = {key:post.key, item:Number(goods.value), open:availability.value === '1', count:quota.valueAsNumber}
    const label = `${t('王室供货','Royal Trading')} · ${post.name} · ${args.open ? t('开启','Open') : t('关闭','Closed')}`
    try { await change('editRoyal',args,label) }
    finally { validate() }
  }
  update(true)
}

export async function royal(root,data) {
  if (!data.length) {
    root.innerHTML = `<p class="realm-note">${t('此存档没有王室供货记录。','This save has no royal trading records.')}</p>`
    return
  }
  // 2.07.02 changed availability rules. Display the separate story / visit
  // conditions without silently advancing the campaign when editing an order.
  const [quests,journal,levels]=await Promise.all([json('quests'),api('journal'),api('knowledge')])
  const gates={16962:1000267,16963:1000459,16968:1000135}
  function requirement(post){
    const key=gates[post.key],varna=post.key===16965
    if(!key&&!varna)return ''
    const done=varna?levels[1002461]>0:journal.quests[key]===5
    const title=varna?t('到访巴尔尼亚','Visit Varnia'):t('完成「'+(quests[key]?.name||key)+'」','Complete “'+(quests[key]?.name||key)+'”')
    const info=varna?t('按地点知识判断，实际访问记录以游戏为准。','Estimated from location knowledge. The game checks the actual visit.'):t('主线任务完成状态','Story quest completion')
    return `<div class="royal-gate" data-done="${done}" title="${info}">${icon(done?'circle-check':'lock-keyhole',15)}<span>${esc(title)}</span><small>${done?t('已记录','Recorded'):t('未记录','Not recorded')}</small></div>`
  }
  root.innerHTML = `<p class="realm-note">${t('2.07.02 起，供货周期为 3 天。选择商品会开启供货并填入最高额度。修改订单不会完成下方解锁条件，游戏可能在刷新时重新计算。','From 2.07.02 the cycle is three days. Selecting goods opens trading at the maximum quota. Editing an order leaves the unlock requirements below unchanged. The game may recalculate orders on refresh.')}</p>
    <div class="realm-grid">${data.map(p=>card(p,requirement(p))).join('')}</div>`
  root.querySelectorAll('.royal-post').forEach((form,i) => connect(form,data[i]))
}
