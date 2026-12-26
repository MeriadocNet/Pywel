import { $, esc, change, dialog, confirmBox, toast } from './app.js'
import { t } from './i18n.js'
import { colorHex } from './life-model.js'

const materials=()=>({m:t('金属','Metal'),c:t('布料','Cloth'),l:t('皮革','Leather'),n:t('通用','General'),x:t('混合','Mixed')})
const number=n=>String(n+1).padStart(2,'0')

export async function dyeDialog(row,data){
  const groups=data.groups.map(key=>{
    const g=data.labels[key]
    return `<option value="${key}">${esc(g?t(g.name,g.en):'#'+key)} · ${esc(g?.code?.split('_').pop()||key)}</option>`
  }).join('')
  const parts=new Map(row.parts.map(x=>[x.part,x]))
  const textures=Array.from({length:data.textures},(_,i)=>`<option value="${i+1}">${number(i)}</option>`).join('')
  const materialsByCode=materials()
  const body=`<div class="dye-work">
    <p>${esc(row.subtitle)} · ${t('物品流水号','Serial')} ${esc(row.serial)}</p>
    <div class="dye-split"><div>
      <div class="dye-head"><b>${t('染色部位','Parts')}</b><button id="dye-all">${t('全选','Select all')}</button></div>
      <div class="dye-parts">${row.slots.map(({part,material})=>{
        const c=parts.get(part)
        return `<label><input type="checkbox" value="${part}"><i style="--color:${c?.colored?'#'+colorHex(c):'transparent'}"></i>
          ${number(part)} · ${esc(materialsByCode[material]||material)}<small>${c?.colored?'#'+colorHex(c):t('原色','Default')}</small></label>`
      }).join('')}</div>
    </div><form id="dye-config">
      <label>${t('颜色','Color')}<input type="color" id="dye-color"><input type="text" id="dye-hex" maxlength="7" required pattern="#?[a-fA-F0-9]{6}" aria-label="RGB"></label>
      <label>${t('染料','Dye')}<select id="dye-group"><option value="0">${t('自定义','Custom')}</option>${groups}</select></label>
      <label>${t('纹理','Texture')}<select id="dye-texture"><option value="0">${t('原纹理','Original')}</option>${textures}</select></label>
      <label>${t('污渍强度','Grime')}<input type="number" min="0" max="100" step="1" placeholder="${t('默认','Default')}" id="dye-grime"></label>
      <label><input type="checkbox" id="dye-hide">${t('隐藏徽记','Hide symbol')}</label>
      <small>${t('勾选多个部位可同时上色。只勾选一个部位时，会读入该部位的原有设置。','Select multiple parts to paint together. Select just one to load its current settings.')}</small>
    </form></div>
    <p class="dye-info"></p>
  </div>`
  const answer=dialog(row.name,body,[['',t('取消','Cancel')],['clear',t('还原原色','Reset parts')],['paint',t('应用染色','Apply dye'),'primary']],'paintbrush')
  const root=$('#modal'), get=selector=>$(selector,root)
  const select=[...root.querySelectorAll('.dye-parts input')]
  const selected=()=>select.filter(input=>input.checked).map(input=>Number(input.value))
  const color=get('#dye-color'),hex=get('#dye-hex'),group=get('#dye-group'),texture=get('#dye-texture'),grime=get('#dye-grime'),hide=get('#dye-hide')
  const update=()=>{
    const slots=selected()
    get('[data-close="paint"]').disabled=slots.length===0||!get('#dye-config').checkValidity()
    get('[data-close="clear"]').disabled=!slots.some(p=>parts.has(p))
    get('.dye-info').textContent=t(`已选 ${slots.length} 个部位 · 同步同一件装备的所有存档引用。`,`${slots.length} selected · All references to this piece are updated together.`)
    get('#dye-all').textContent=slots.length===select.length?t('清空选择','Deselect all'):t('全选','Select all')
  }
  const read=()=>{
    const slots=selected()
    if(slots.length===1){
      const part=parts.get(slots[0])
      color.value=hex.value='#'+colorHex(part)
      group.value=String(part?.group||0)
      texture.value=String(part?.texture||0)
      grime.value=String(part?.grime??'')
      hide.checked=!!part?.hideSymbol
    }
    update()
  }
  get('#dye-all').onclick=()=>{
    const check=selected().length!==select.length
    for(const input of select)input.checked=check
    read()
  }
  select[0].checked=true
  for(const input of select)input.onchange=read
  color.oninput=()=>{hex.value=color.value}
  hex.oninput=()=>{if(hex.checkValidity())color.value='#'+hex.value.replace('#','')}
  get('#dye-config').oninput=update
  get('#dye-config').onsubmit=e=>e.preventDefault()
  read()
  const action=await answer
  if(action!=='paint'&&action!=='clear')return
  const slots=selected()
  if(!slots.length||action==='paint'&&!get('#dye-config').checkValidity())return toast(t('请核对染色设置。','Check the dye settings.'))
  const params={action,index:row.index,key:row.key,serial:row.serial,slots,
    rgb:color.value.slice(1),group:+group.value,texture:+texture.value,hideSymbol:hide.checked,
    grime:grime.value===''?null:grime.valueAsNumber,allowFirst:data.first}
  if(data.first&&!await confirmBox(t('首次写入染色记录','First dye record'),
    t('将为这份存档添加 2.07 染色结构。已通过编辑器回读，尚未在游戏内验证。建议另存新槽位。','This adds the 2.07 dye structure. Verified by reopening in Pywel only. Use a new save slot.'),t('继续','Continue')))return
  await change('dyeGear',params,(action==='paint'?t('装备染色','Dye gear'):t('还原原色','Reset dye'))+' · '+row.name+' × '+slots.length)
}
