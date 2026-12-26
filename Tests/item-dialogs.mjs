import {existsSync,readFileSync} from 'node:fs'
import {test} from 'node:test'
import assert from 'node:assert/strict'

// Run the actual pickers against an in-memory WebView. No request leaves the test.
globalThis.pywelLanguage = 'zh-CN'
globalThis.Image = class {}
const elements = new Map()
function select(selector) {
  if (!elements.has(selector)) elements.set(selector,node())
  return elements.get(selector)
}
const node = () => ({
  style:{}, classList:{toggle(){}}, setAttribute(){}, insertAdjacentHTML(){},
  addEventListener(type,fn){this['emit'+type]=fn},
  focus(){},replaceChildren(){},querySelectorAll:()=>[],querySelector:select,value:'',
  clientWidth:400,clientHeight:400,setPointerCapture(){},
  getBoundingClientRect:()=>({left:0,top:0,width:400,height:400})
})
globalThis.document = {documentElement:{},body:node(),querySelector:select,createElement:node,addEventListener(){}}
let receive
globalThis.window = {addEventListener(){},chrome:{webview:{
  addEventListener(_,callback){receive=callback},
  postMessage({id,op}){
    assert.ok(op==='config' || op==='init',op)
    queueMicrotask(()=>receive({data:{id,reply:op==='config'?{}:null}}))
  }
}}}
await import('../ui/app.js')
const {chooseCompanion} = await import('../ui/companions.js')
const {itemImageUrl,previewItem} = await import('../ui/item-image.js')
const {setLocale,englishView} = await import('../ui/i18n.js')
await new Promise(resolve=>setImmediate(resolve))
const modal = select('#modal')
modal.showModal = () => { modal.open=true }
function close(answer='') {
  modal.open=false
  modal.returnValue=answer
  modal.onclose()
}

test('experimental mount selection, full-width ID, cancel and explicit confirmation',async()=>{
  const groups = [
    {group:'horse',choices:[{key:1}]},
    {group:'experimental',choices:[{key:60007,kind:'experimental',unique:true,noSlots:true}]}
  ]
  const people = {1:{name:'普通马'},60007:{name:'黄金之星',en:'Golden Star'}}
  for (const lang of ['zh-CN','en-US']) {
    setLocale(lang)
    for (const confirm of [false,true]) {
      const answer=chooseCompanion('horse',{groups},{},people,[])
      assert.match(modal.innerHTML,/实验性坐骑|Experimental mounts/)
      const search=select('input'), type=select('select'), list=select('.cp-list')
      type.value='experimental'
      type.onchange()
      for (const word of ['＃６０００７','Golden Star','黄金之星']) {
        search.value=word
        search.oninput()
        assert.match(list.innerHTML,/data-key="60007"/)
        assert.doesNotMatch(list.innerHTML,/data-key="1"/)
      }
      list.onclick({target:{closest:()=>({dataset:{key:'60007'}})}})
      assert.match(select('.cp-hint').textContent,/首领角色|is a boss/)
      close('apply')
      await Promise.resolve()
      assert.ok(modal.open)
      assert.match(modal.innerHTML,/保存至新槽位|Save to New Slot/)
      close(confirm?'yes':'')
      assert.deepEqual((await answer)?.data,confirm?{key:60007,action:'add',experimental:true}:undefined)
      search.value=type.value=''
    }
    const answer=chooseCompanion('horse',{groups},{},people,[])
    select('.cp-list').onclick({target:{closest:()=>({dataset:{key:'1'}})}})
    close('apply')
    assert.deepEqual((await answer).data,{key:1,action:'add'})
    assert.ok(!modal.open)
  }
})

test('image preview uses the game image first, zooms, pans, resets and falls back safely',async()=>{
  setLocale('zh-CN')
  const info={image:'catalog/item-images/410011.webp',icon:'catalog/icons/410011.webp'}
  const answer=previewItem(410011,'摩斯肯上半身分身','杂货',info)
  const img=select('img'), canvas=select('.item-canvas')
  assert.equal(img.src,'https://catalog.pywel.local/item-images/410011.webp')
  img.naturalWidth=img.naturalHeight=256
  img.onload()
  assert.equal(select('output').textContent,'256 × 256')
  for(let i=0;i<10;i++)canvas.onwheel({preventDefault(){},deltaY:-1,clientX:200,clientY:200})
  assert.equal(select('[data-zoom=fit]').textContent,'500%')
  canvas.onpointerdown({pointerId:1,button:0,clientX:100,clientY:100})
  canvas.onpointermove({pointerId:1,clientX:160,clientY:150})
  assert.equal(img.style.transform,'translate(60px,50px) scale(5)')
  canvas.ondblclick()
  assert.equal(img.style.transform,'translate(0px,0px) scale(1)')
  close()
  await answer
  assert.equal(img.onload,null)
  const fallback=previewItem(410011,'<img>','Misc',info)
  assert.match(modal.innerHTML,/&lt;img&gt;/)
  img.onerror()
  assert.equal(img.src,'https://catalog.pywel.local/icons/410011.webp')
  img.onerror()
  assert.match(select('[role=status]').textContent,/暂无可用图片/)
  close()
  await fallback
  for(const bad of ['https://example.org/1.webp','catalog/icons/../42.webp','catalog/icons/a.webp',null])
    assert.equal(itemImageUrl(bad),'')
  setLocale('en-US')
  const absent=previewItem(1,'No image','Archived',{})
  assert.match(select('[role=status]').textContent,/No image available/)
  close()
  await absent
})

const {riskReason,confirmRisk} = await import('../ui/item-risk.js')
const {indexOutfits,filterOutfits,wardrobe} = await import('../ui/npc-outfits.js')
const {itemIndex,inGroup,itemQuery} = await import('../ui/item-search.js')
const read = (name,base='catalog/')=>JSON.parse(readFileSync(new URL('../'+base+name+'.json',import.meta.url),'utf8'))

test('story, special and archived rows require a positive, localized choice each time',async()=>{
  const items = {
    1:{code:'Money'},2:{code:'Item_Quest_Letter'},3:{code:'Memo'},4:{code:'Ordinary'},
    5:{code:'Some_Story_Item'},6:{groups:[['特殊重要物品','Important Items']]},7:{code:'Document'},8:{code:'Potion'}
  }
  const cfg = {itemAccess:{1:'money',2:'bag5',3:'collection',4:'normal',5:'normal',6:'experimental',7:'bag3',8:'charges'},
    questItems:[2,3],archivedItems:{9:{name:'Old'}},rewards:{}}
  const {byKey,options} = itemIndex(items,cfg)
  assert.deepEqual(options.filter(r=>inGroup(r,'story')).map(r=>r.key).sort(),[2,3,5,6])
  assert.deepEqual(options.filter(r=>r.questBag).map(r=>r.key).sort(),[2,3])
  assert.ok(itemQuery('剧情物品')(byKey.get(3),byKey.get(3)))
  assert.ok(itemQuery('只读')(byKey.get(7),byKey.get(7)))
  assert.equal(riskReason(byKey.get(4)),'')
  for (const lang of ['zh-CN','en-US']) {
    setLocale(lang)
    for(const r of options.filter(r=>r.key!==4)) {
      assert.ok(riskReason(r))
      for (const button of ['','ok','yes']) {
        const answer=confirmRisk(r,'<script>',2,'Inventory')
        assert.match(modal.innerHTML,lang==='zh-CN'?/无视风险继续添加/:/Ignore risks and add anyway/)
        assert.match(modal.innerHTML,/保存至新槽位|Save to New Slot/)
        assert.ok(modal.innerHTML.includes('&lt;script&gt; · #'+r.key+' × 2 → Inventory'))
        assert.ok(modal.innerHTML.indexOf('data-close=""')<modal.innerHTML.indexOf('data-close="yes"'))
        close(button)
        assert.equal(await answer,button==='yes')
      }
    }
  }
})

for(const base of ['catalog/','expansion/catalog/']) {
  if(!existsSync(new URL('../'+base+'npc-outfits.json',import.meta.url))) continue
  test(base+' NPC clothing, related gear, same-model clues and name priority',()=>{
    const npc=read('npc-outfits',base), people=read('characters',base), items=read('items',base)
    assert.deepEqual(Object.keys(npc),Object.keys(people))
    for(const row of Object.values(npc)){
      assert.equal(row.unreadable,false)
      assert.ok(row.items.every(id=>items[id]) && row.clothes.every(id=>row.items.includes(id)))
      assert.ok(row.similar.every(id=>items[id] && !row.items.includes(id)))
    }
    for(const en of [false,true]){
      setLocale(en?'en-US':'zh-CN')
      const rows=indexOutfits(npc,people,en?englishView('items',items):items,read(en?'knowledge-en':'knowledge',base))
      const find=(s,g='',c=false)=>filterOutfits(rows,g,s,c)
      for(const name of ['芦苇恶魔','Reed Devil','＃５５５０４']) assert.equal(find(name)[0].key,55504)
      assert.ok(find('芦苇恶魔','boss',true)[0].clothes.includes(113742))
      assert.ok(find('#55551','boss').length)
      assert.ok(find('410011').some(r=>r.key===1001162))
      assert.ok(find('1002938','witch')[0].clothes.length===0)
      assert.equal(find('#32701','story').length,0)
      assert.equal(find('#1','allies')[0].key,1)
      assert.ok(find('#404','story',true)[0].clothes.includes(1000009))
      if(npc[1002938].similar.length)
        assert.ok(find('Areciel','witch',true).some(r=>r.similar.includes(1000012)))
    }
  })
}

test('outfit picker defaults to all groups and returns an item for inspection only',async()=>{
  setLocale('zh-CN')
  globalThis.fetch=async url=>({ok:true,json:()=>read(new URL(url).pathname.slice(1,-5))})
  globalThis.ResizeObserver=class {observe(){} disconnect(){}}
  modal.close=close
  const rail=select('aside'), detail=select('section')
  rail.addEventListener=()=>{}
  const answer=wardrobe(read('items'),new Map([[113742,{kind:'normal'}]]),()=>'')
  await new Promise(resolve=>setImmediate(resolve))
  assert.match(modal.innerHTML,/NPC 服装与装备/)
  const input=select('input[type=search]')
  input.value='芦苇恶魔'
  input.oninput()
  assert.match(detail.innerHTML,/data-npc-item="113742"/)
  detail.onclick({target:{closest:()=>({dataset:{npcItem:'113742'}})}})
  assert.equal(await answer,113742)
})

test('Inventory, Quest Items and Kuku Pot preserve the selected target and wait for consent',async()=>{
  const {state} = await import('../ui/app.js')
  const {bag} = await import('../ui/bag.js')
  const {webview} = window.chrome
  const sender = webview.postMessage, errors = console.error
  const changes=[]
  const data=read('item-layouts')
  const key=+Object.keys(data).find(k=>data[k].bag===5)
  const inventory={doc:state.doc,config:state.config}
  // Emulate a validation error after capture. This exercises the real submit
  // handler and re-enables the button without applying even a mocked edit.
  webview.postMessage=request=>{
    const {id,op}=request
    if(op==='inventory')return queueMicrotask(()=>receive({data:{id,reply:[]}}))
    assert.equal(op,'change')
    changes.push(request)
    queueMicrotask(()=>receive({data:{id,error:'captured only'}}))
  }
  console.error=e=>{if(e.message!=='captured only')errors(e)}
  try {
    globalThis.fetch=async url=>({ok:true,json:()=>read(new URL(url).pathname.slice(1,-5))})
    globalThis.ResizeObserver=class {observe(){} disconnect(){}}
    setLocale('zh-CN')
    state.doc={file:{path:'offline'},used:0,capacity:100,storageUsed:0,storageCapacity:1000,
      storageAvailable:true,hasQuestBag:true,revision:0}
    const pots=Object.keys(data).filter(k=>data[k].kukuPot).map(Number)
    assert.equal(pots.length,133)
    assert.equal(pots.filter(k=>data[k].bag===2).length,18)
    const gear=pots.find(k=>data[k].bag===2)
    Object.assign(state.doc,{kukuPotOwned:true,kukuPotAvailable:true,kukuPotCapacity:240,kukuPotUsed:0})
    state.config={questItems:[key],kukuPotItems:pots,itemAccess:{[key]:'bag5',...Object.fromEntries(pots.map(k=>[k,data[k].bag===2?'normal':'bag13']))},rewards:{},dlcItems:[]}
    const root=node(),pot=Object.assign(node(),{dataset:{place:'13'}})
    root.querySelectorAll=selector=>selector==='[data-place]'?[pot]:[]
    await bag(root)
    await select('.bag-add').emitclick({})
    const search=select('.bag-filters input')
    search.value='#'+key
    search.emitinput()
    assert.match(select('.bag-details').innerHTML,/添加到任务物品/)
    select('input').valueAsNumber=2
    select('[data-op=add] input').valueAsNumber=2
    for (const dest of [2,5]) {
      const fire=()=>dest===2?select('[data-op="add"]').emitsubmit({preventDefault(){}}):select('.bag-quest').emitclick({})
      const prior=changes.length
      for(const submit of [false,true]){
        const operation=fire()
        assert.equal(changes.length,prior)
        assert.match(modal.innerHTML,/无视风险继续添加/)
        assert.ok(modal.innerHTML.includes('#'+key+' × 2 → '+(dest===5?'任务物品':'随身背包')))
        close(submit?'yes':'')
        await operation
        assert.equal(changes.length,prior+Number(submit))
        if(submit)close()
      }
      const change=changes.at(-1)
      assert.deepEqual([change.command,change.key,change.bag,change.value,change.riskAccepted],['add',key,dest,2,true])
    }
    search.value='#'+gear
    search.emitinput()
    assert.match(select('.bag-details').innerHTML,/bag-pot/)
    select('input').valueAsNumber=1
    select('[data-op=add] input').valueAsNumber=1
    for(const shortcut of [true,false]){
      if(!shortcut){
        await pot.emitclick({})
        await select('.bag-add').emitclick({})
        assert.equal(select('.bag-head h2').textContent,'添加到嘟嘟鸟铁锅')
        search.value=''
        search.emitinput()
        assert.match(select('.bag-head span').textContent,/133/)
        search.value='#'+gear
        search.emitinput()
        assert.doesNotMatch(select('.bag-details').innerHTML,/bag-pot/)
      }
      const prior=changes.length
      for(const submit of [false,true]){
        const operation=shortcut?select('.bag-pot').emitclick({}):select('[data-op="add"]').emitsubmit({preventDefault(){}})
        assert.equal(changes.length,prior)
        assert.match(modal.innerHTML,/无视风险继续添加/)
        assert.match(modal.innerHTML,/嘟嘟鸟铁锅/)
        close(submit?'yes':'')
        await operation
        assert.equal(changes.length,prior+Number(submit))
        if(submit)close()
      }
      const change=changes.at(-1)
      assert.deepEqual([change.command,change.key,change.bag,change.value,change.riskAccepted],['add',gear,13,1,true])
      assert.ok(!change.experimental&&!change.attributes)
    }
  } finally {
    console.error=errors
    webview.postMessage=sender
    Object.assign(state,inventory)
  }
})
