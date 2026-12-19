import {test} from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync,existsSync} from 'node:fs'
import {itemIndex,itemQuery,inGroup} from '../ui/item-search.js'

const load = file => JSON.parse(readFileSync(new URL('../'+file+'.json',import.meta.url),'utf8'))
globalThis.document = {documentElement:{}}
globalThis.pywelLanguage = 'zh-CN'
const {englishView} = await import('../ui/i18n.js')

const base = load('catalog/items')
const hasDlc = existsSync(new URL('../expansion/catalog/items.json',import.meta.url))
const local = hasDlc ? load('expansion/catalog/items') : base
const layouts = load((hasDlc ? 'expansion/' : '')+'catalog/item-layouts')
const cfg = {
  dlc:hasDlc, dlcItems:Object.keys(local).filter(k=>!base[k]).map(Number),
  rewards:{13604:'deluxe',1000521:'deluxe',10044:'ultimate',1001422:'preorder',1000303:'ps5',1002555:'scout'},
  itemAccess:{200997:'experimental',1006028:'experimental',13604:'normal',10044:'normal',1000521:'normal'},
  archivedItems:{1002039:{name:'Sealed Abyss Artifact',en:'Sealed Abyss Artifact',code:'Sealed_Abyss_Artifact_0142'}},
  customizable:[200997,13604]
}

test('all current names, categories, codes and IDs resolve in both UI languages',()=>{
  assert.deepEqual(Object.keys(layouts),Object.keys(local))
  for (const en of [false,true]) {
    const data = en ? englishView('items',local) : local
    const {options,byKey} = itemIndex(data,cfg,en)
    assert.equal(new Set(options.map(i=>i.key)).size,options.length)
    for (const [id,info] of Object.entries(local)) {
      const row = byKey.get(+id)
      assert.ok(row,id)
      assert.equal(layouts[id].stack,info.maxStack)
      for (const q of [info.name,info.en,info.code,info.category,info.categoryEn,'#'+id])
        if (q) assert.ok(itemQuery(q)(row,row),id+' '+q)
    }
  }
})

test('exact ID, edition groups, normalized words, unused and archived items',()=>{
  const {options,byKey} = itemIndex(local,cfg)
  const find = q => {
    const matches = itemQuery(q)
    return options.filter(row=>matches(row,row)).map(row=>row.key).sort((a,b)=>a-b)
  }
  assert.deepEqual(find('＃２００９９７'),[200997])
  assert.deepEqual(find('TestSword'),[200997])
  assert.deepEqual(find('test sword'),[200997,1000675])
  assert.deepEqual(find('豪华版'),[13604,1000521])
  assert.deepEqual(find('Deluxe'),find('豪华版'))
  assert.deepEqual(find('Collector’s Edition'),[10044,13604,1000521])
  assert.deepEqual(find('典藏版'),find("Collector's Edition"))
  assert.deepEqual(find('Pre-order'),[1001422])
  assert.deepEqual(find('PlayStation 5'),[1000303])
  assert.deepEqual(find('Twitch'),[1002555])
  assert.deepEqual(find('DLC'),cfg.dlcItems)
  assert.ok(find('测试').includes(200997))
  assert.ok(find('废案').includes(1006028))
  assert.ok(find('被封印的阿比斯神器').includes(1002039))
  assert.ok(find('KAIROS 头盔').includes(1000521))
  assert.ok(find('Gregor OneHandShield').includes(1001422))
  assert.ok(inGroup(byKey.get(200997),'experimental'))
  assert.ok(inGroup(byKey.get(1002039),'archived'))
  assert.ok(!itemIndex(local,{...cfg,dlc:false}).options.some(row=>row.dlc))
})
