import {test} from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync,existsSync} from 'node:fs'
import {itemIndex,itemQuery,inGroup,searchableItem} from '../ui/item-search.js'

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
  itemAccess:{200997:'experimental',1006028:'experimental',13604:'normal',10044:'normal',1000521:'normal',
    410011:'normal',410012:'normal'},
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

test('Muskan clones are discoverable in both catalogs and languages, including shortened names',()=>{
  for (const items of new Set([base,local])) for (const en of [false,true]) {
    const index=itemIndex(en ? englishView('items',items) : items,{...cfg,dlc:items!==base},en)
    const find = q => {
      const matches=itemQuery(q)
      return index.options.filter(row=>matches(row,row)).map(row=>row.key)
    }
    for (const query of ['摩斯肯分身','摩斯肯上/下半身分身','摩斯肯上下半身分身','摩斯肯分身 杂货',
      'Muskan Clone','Muskan’s Upper/Lower Body Clone','Muscan_Ghost_Fist','＃４１００１１、＃４１００１２'])
      assert.deepEqual(find(query),[410011,410012],query)
    for (const query of ['摩斯肯上半身分身','摩斯肯 上半身','Muskan Upper Body Clone','Item ID: 410011','物品编号 #410011'])
      assert.deepEqual(find(query),[410011],query)
    for (const query of ['摩斯肯下半身分身','摩斯肯下身分身','Muscan_Ghost_Fist_I','编号：410012'])
      assert.deepEqual(find(query),[410012],query)
    assert.deepEqual(find('摩斯肯分身 盔甲'),[])
    assert.ok(find('测试剑').includes(200997))
    assert.ok(find('开发成长戒指').includes(620911))
    assert.ok(find('测试头盔').includes(1000907))
    assert.ok(find('Ledgermain').includes(1002932))
    assert.ok(find('Gear Blueprint: Ledgermain').includes(1003736))
  }
})

test('bonus search covers reward synonyms without dropping edition filters',()=>{
  const rows=itemIndex(local,cfg).options
  const find=q=>{
    const matches=itemQuery(q)
    return rows.filter(r=>matches(r,r)).map(r=>r.key).sort((a,b)=>a-b)
  }
  const all=Object.keys(cfg.rewards).map(Number).sort((a,b)=>a-b)
  for(const query of ['特典','全部特典','所有特典','特典物品','全部特典与活动',
    'bonuses','rewards','bonus items','All bonuses & events','all bonuses and events'])
    assert.deepEqual(find(query),all,query)
  assert.deepEqual(find('特典物品 盾牌'),[13604,1001422])
  assert.deepEqual(find('Pre-order bonuses'),[1001422])
  assert.deepEqual(find('豪华版特典'),[13604,1000521])
})

test('gear search includes compatible names, code, stat and skill text',()=>{
  const gem=searchableItem(123,{name:'测试齿轮',en:'Sample Gear',code:'Skill_Effect_Sample'},['暴击率等级 +2','弓箭造成额外伤害'])
  for (const query of ['#123','Ｓａｍｐｌｅ','测试齿轮','skill effect sample','暴击率 +2','额外伤害'])
    assert.ok(itemQuery(query)(gem,gem),query)
  assert.ok(!itemQuery('#12')(gem,gem))
})

test('secondary game groups keep the inventory category and resolve both languages',()=>{
  for (const items of new Set([base,local])) for (const en of [false,true]) {
    const {options,byKey}=itemIndex(en ? englishView('items',items) : items,{...cfg,dlc:items!==base},en)
    const find = q => {
      const matches=itemQuery(q)
      return options.filter(row=>matches(row,row)).map(row=>row.key)
    }
    for (const q of ['臂铠 摩斯肯','武器 摩斯肯','单手武器 摩斯肯','Gauntlet Muskan','Gauntlets Muskan','Weapon Muskan Clone'])
      assert.deepEqual(find(q),[410011,410012],q)
    assert.equal(items[410011].category,'杂货')
    for (const q of ['损坏的装备','Damaged Gear','破损的装备']) assert.ok(find(q).includes(121029),q)
    for (const q of ['神秘','杂项','Mystery']) assert.ok(find(q).includes(4334),q)
    for (const q of ['独特防具','特殊装备制作方法','头盔','盔甲']) assert.ok(find(q).includes(101009),q)
    const terms=new Map()
    for (const [id,info] of Object.entries(items)) {
      const row=byKey.get(+id)
      assert.ok(Array.isArray(info.groups),id)
      for (const group of info.groups) for (const label of group) if (label) {
        if (!terms.has(label)) terms.set(label,itemQuery(label))
        assert.ok(terms.get(label)(row,row),id+' '+label)
      }
    }
  }
})

test('item detail URLs resolve exactly by code without dropping numbered variants',()=>{
  const {options,byKey}=itemIndex(local,cfg)
  const find=q=>{
    const match=itemQuery(q)
    return options.filter(r=>match(r,r)).map(r=>r.key)
  }
  const path='https://crimsondesert.gaming.tools/zh-hans/items/'
  assert.deepEqual(find(path+'muscan_ghost_fist'),[410011])
  assert.deepEqual(find(path+'muscan_ghost_fist_i/?lang=zh#stats'),[410012])
  assert.deepEqual(find(path+'quest_brokenvisionpro_bremer'),[4334])
  assert.deepEqual(find(path+'dimfeld_platearmor_gloves'),[121029])
  assert.deepEqual(find(path+'makutan_platearmor_helm'),[101009])
  assert.deepEqual(find(path+'not_a_local_item'),[])
  assert.deepEqual(find(path+'bad%zz'),[])
  assert.deepEqual(find(path.replace('zh-hans','en')+'Muscan_Ghost_Fist'),[410011])
  for(const [id,info] of Object.entries(local)) {
    const row=byKey.get(+id)
    assert.ok(itemQuery(path+encodeURIComponent(info.code.toLowerCase()))(row,row),id)
  }
  for(const q of ['410,011','摩斯肯（410011）','摩斯肯#410011','摩斯肯分身 · #410011'])
    assert.deepEqual(find(q),[410011],q)
  assert.deepEqual(find('摩斯肯下半身分身 · #410012 · 右键查看大图'),[410012])
  assert.ok(find('Archive Entry #100').includes(1004358))
  for(const q of ['410011；410012','ID 410011/410012','编号：#410011、#410012','摩斯肯上， 下半身分身'])
    assert.deepEqual(find(q),[410011,410012],q)
  assert.deepEqual(find('摩斯肯下半身分身 #410011'),[])
})
