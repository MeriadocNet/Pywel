import { test } from 'node:test'
import assert from 'node:assert/strict'

// Exercise the real editor change / dialog flow with an in-memory WebView bridge.
// No game, saved files, downloads or plugin installation are involved.
globalThis.pywelLanguage = 'zh-CN'
globalThis.Image = class {}
const elements = new Map()
const node = () => ({
  style:{}, classList:{toggle(){}}, setAttribute(){}, insertAdjacentHTML(){},
  replaceChildren(){}, querySelectorAll:()=>[], querySelector:select
})
function select(id) {
  if (!elements.has(id)) elements.set(id,node())
  return elements.get(id)
}
globalThis.document = {documentElement:{}, body:node(), querySelector:select, createElement:node, addEventListener(){}}
const key = 1001422, events = [], prompts = []
let receive, status, answer, installError, noOp, rejectEdit
const modal = select('#modal')
modal.showModal = () => {
  modal.open = true
  events.push('dialog')
  prompts.push(modal.innerHTML)
  queueMicrotask(()=> {
    modal.open = false
    modal.returnValue = modal.innerHTML.includes('data-close="install"') ? answer : ''
    modal.onclose()
  })
}
const summary = {labels:[], revision:0, file:{name:'slot0',path:'test'},blocks:1}
globalThis.window = {addEventListener(){},chrome:{webview:{
  addEventListener(_,fn){receive=fn},
  postMessage({id,op,label,loader,bin}){
    let reply, error
    if (op==='config') reply = {rewards:{[key]:'preorder',13604:'deluxe',300023:'ultimate'}}
    else if (op==='init') reply = null
    else if (op==='browse') reply = {rows:[]}
    else if (op==='change') {
      events.push('change')
      if (rejectEdit) error = 'full'
      else reply = {...summary,revision:1,labels:noOp?[]:[label]}
    } else if (op==='rewardGuard') {
      events.push('inspect')
      reply = status
    } else if (op==='installRewardGuard') {
      events.push({loader,bin})
      reply = {installed:true}
      error = installError
    } else throw Error('Unexpected request '+op)
    queueMicrotask(()=>receive({data:{id,reply,error}}))
  }
}}}
const {state,change} = await import('../ui/app.js')
const {setLocale} = await import('../ui/i18n.js')
const {protectRewards} = await import('../ui/reward-guard.js')
await new Promise(resolve=>setImmediate(resolve))
function reset(){
  state.tab='fields'
  state.doc = summary
  status = {bin:'test-game',dmm:true,needsLoader:false,installed:false,present:false}
  events.length = prompts.length = 0
  answer = ''
  installError = undefined
  noOp = rejectEdit = false
  setLocale('zh-CN')
}

test('prompt follows a successful addition, and dismissing keeps it pending',async()=>{
  for (const [op,args] of [
    ['add',{key,bag:2}], ['add',{key:13604,bag:8,attributes:{}}],
    ['editWarehouse',{action:'add',key:300023}], ['editCargo',{action:'add',item:key}],
    ['wear',{item:key,source:''}], ['editAnimal',{action:'gear',item:key,source:''}],
    ['recoverItem',{key,bag:2}], ['recoverItem',{key,bag:8}]
  ]) {
    reset()
    assert.equal(await change(op,args,'added'),true)
    assert.deepEqual(events,['change','inspect','dialog'])
    assert.match(prompts[0],/是否安装特典保护插件？/)
    assert.match(prompts[0],/暂不安装/)
    assert.doesNotMatch(prompts[0],/取消添加|仅添加物品/)
    assert.deepEqual(state.doc.labels,['added'])
  }
})

test('ordinary items, existing gear, socket restoration, history and no-ops skip inspection',async()=>{
  for (const [op,args] of [
    ['add',{key:9102}],['wear',{item:key,source:'123'}],['editAnimal',{action:'gear',item:key,source:'123'}],
    ['editCargo',{action:'load',item:key}],['editWarehouse',{action:'move',key}],
    ['recoverItem',{key,bag:0}],['undo',{}],['redo',{}],['historyToggle',{}]
  ]) {
    reset()
    await change(op,args)
    assert.deepEqual(events,['change'])
  }
  reset()
  noOp=true
  await change('add',{key})
  assert.deepEqual(events,['change'])
})

test('installed plugin or existing plugin file suppresses a repeated installation prompt',async()=>{
  for (const installed of [true,false]) {
    reset()
    Object.assign(status,{installed,present:true,needsLoader:!installed})
    await change('add',{key})
    assert.deepEqual(events,['change','inspect'])
  }
})

test('installation needs confirmation and only offers a loader when missing',async()=>{
  for (const loader of [true,false]) {
    reset()
    setLocale('en-US')
    Object.assign(status,{needsLoader:loader,dmm:!loader,version:'10.1.4'})
    answer='install'
    assert.equal(await change('add',{key}),true)
    assert.deepEqual(events,['change','inspect','dialog',{loader,bin:'test-game'}])
    assert.match(prompts[0],/Install Reward Guard\?/)
    assert.equal(prompts[0].includes('Ultimate ASI Loader'),loader)
  }
})

test('conflicts and failed installations preserve edits, with a manual retry option',async()=>{
  reset()
  status.blocked='conflict'
  await change('add',{key})
  assert.doesNotMatch(prompts[0],/data-close="install"/)
  assert.deepEqual(events,['change','inspect','dialog'])
  reset()
  answer='install'
  installError='close game'
  assert.equal(await change('add',{key},'added'),true)
  assert.deepEqual(state.doc.labels,['added'])
  assert.match(prompts[1],/特典物品仍在待写入的修改中/)
  reset()
  status.present=true
  status.needsLoader=true
  await protectRewards(false)
  assert.match(prompts[0],/>安装加载器</)
  assert.doesNotMatch(prompts[0],/特典物品已添加/)
})

test('failed edits never ask to install',async t=>{
  reset()
  rejectEdit=true
  t.mock.method(console,'error',()=>{})
  await change('add',{key})
  assert.deepEqual(events,['change','dialog'])
  assert.doesNotMatch(prompts[0],/data-close="install"/)
  assert.equal(state.doc,summary)
})
