import {test} from 'node:test'
import assert from 'node:assert/strict'
import {existsSync,readFileSync} from 'node:fs'
import {npcIdentity,relationshipIndex,matchRelationships} from '../ui/relationship-model.js'
import {kinds} from '../ui/npc-groups.js'

const profiles={
  50:{shared:true,groups:['witch','story'],code:'Witch_A',journal:[100,100]},
  51:{shared:true,groups:['unique'],code:'Named_B',journal:[]},
  52:{shared:false,groups:['resident'],code:'N_field',journal:[]},
  53:{shared:false,groups:['elite'],code:'Soldier',journal:[]},
  54:{shared:true,groups:['boss'],code:'BossTest',journal:[]}
}
const entry=(key,instance=0,playable=0)=>({key,instance,playable,value:42,daily:[],editable:true,copies:[]})
const data={canCreate:true,rewardOnly:[54],rows:[{...entry(50),daily:[2,4],copies:[3]},
  entry(50,0,4),entry(52,14),entry(52,18),entry(57,27)]}
const names={50:{name:'女巫',en:'Jade Witch'},4:{name:'达米安',en:'Damian'},52:{name:'居民',en:'Resident'}}
const journal={100:'星光'}
const index=relationshipIndex(data,profiles,names,journal,true,{57:{groups:['allies'],code:'Grey',journal:[]}},
  [{paths:{100:[2,201]},groups:{2:{name:'People'},201:{name:'Greymanes',zh:'灰鬃'}}}])
const match=(q,kind='',group='')=>matchRelationships(index,{q,kind,group},{52:49,53:93})

test('one row per actual relationship, templates only fill missing NPCs',()=>{
  assert.equal(index.length,8)
  assert.equal(index.length,new Set(index.map(npcIdentity)).size)
  assert.deepEqual(match('#52').map(npcIdentity),['52/14/0','52/18/0'])
  assert.deepEqual(match('＃５２ ＠１８').map(npcIdentity),['52/18/0'])
  assert.deepEqual(match('@3').map(npcIdentity),['50/0/0'])
  assert.equal(match('#50','bond')[0].player,'Damian')
  assert.equal(match('','daily').length,1)
  assert.equal(match('','active').length,5)
  assert.equal(match('','edit').length,6)
  assert.equal(match('','new')[0].key,51)
  assert.equal(match('','waiting')[0].editable,false)
  assert.equal(match('#54')[0].source,'protected')
  assert.equal(match('#54')[0].editable,false)
  assert.equal(match('','preset').length,3)
  assert.equal(match('','','allies')[0].key,57)
})

test('alternate scripts, knowledge links and previously defined NPC groups',()=>{
  for(const q of ['Jade-Witch','女巫','Witch_A','星光','K#100','k#100','灰鬃','Greymanes','Story characters']){
    assert.deepEqual(match(q,'','witch').map(npcIdentity),['50/0/0','50/0/4'],q)
  }
  assert.deepEqual(match('K#10'),[])
  assert.deepEqual(match('#5'),[])
  assert.deepEqual(match('BossTest','','story'),[])
  const closed=relationshipIndex({...data,canCreate:false},profiles,names,journal)
  assert.equal(closed.find(r=>r.key===51).editable,false)
})

for(const mode of ['','expansion/']){
  const file=id=>new URL('../'+mode+'catalog/'+id+'.json',import.meta.url)
  if(!existsSync(file('npc-relations')))continue
  test((mode||'base/')+'all profiles have stable group membership and valid knowledge references',()=>{
    const read=id=>JSON.parse(readFileSync(file(id),'utf8').replace(/^\uFEFF/,''))
    const p=read('npc-relations'),wardrobe=read('npc-outfits'),actors=read('characters')
    const ref={...read('knowledge-groups').paths,...read('knowledge-hidden').paths}
    assert.ok(Object.keys(p).length>4000)
    assert.ok(Object.values(p).some(r=>r.groups.includes('witch')&&r.shared))
    assert.ok(Object.values(p).some(r=>r.groups.includes('boss')))
    for(const [key,r] of Object.entries(p)){
      assert.ok(actors[key],key)
      assert.equal(typeof r.shared,'boolean')
      assert.ok(r.groups.length&&r.groups.every(g=>g&&Object.hasOwn(kinds,g))&&!r.groups.includes('hero'),key)
      assert.deepEqual(r.groups,wardrobe[key].groups,key)
      assert.deepEqual(r.journal,wardrobe[key].journal,key)
      assert.ok(r.journal.every(k=>ref[k]),key)
    }
  })
}
