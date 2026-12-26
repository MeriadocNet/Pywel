import {test} from 'node:test'
import assert from 'node:assert/strict'
import {existsSync,readFileSync} from 'node:fs'
import {knowledgeChanges,knowledgeGraph,knowledgeRange} from '../ui/knowledge-graph.js'
import {tabSplit} from '../ui/navigation.js'

const tree={roots:[10,20],groups:{
  10:{name:'生物',en:'Creatures',parent:0,children:[11,12],keys:[23,400]},
  11:{name:'Birds',zh:'鸟类',parent:10,children:[],keys:[230,31]},
  12:{name:'Fish',parent:10,children:[],keys:[32]},
  20:{name:'Places',parent:0,children:[],keys:[41]}
},codes:{230:'Flag_Raven'}}
const names={23:'Fox',230:'Black Crow',31:'Owl',41:'Forest'}
const limits={23:3,230:1,31:2,41:1,400:0},levels={23:1,230:1,31:0}
const dlc=new Set([230,400])
const graph=(only=false,unread)=>knowledgeGraph(tree,limits,names,levels,dlc,only,unread)

test('direct entries precede subgroups and only available entries count towards progress',()=>{
  const {root,groups,paths}=graph()
  assert.deepEqual(root.children,[10,20])
  assert.deepEqual(root.members,[23,230,31,41])
  assert.deepEqual(groups.get(10).keys,[23])
  assert.deepEqual(groups.get(10).children,[11])
  assert.ok(!groups.has(12))
  assert.deepEqual(paths.get(23),[10])
  assert.deepEqual(paths.get(230),[10,11])
  assert.deepEqual([root.known,root.maxed],[2,1])
  assert.deepEqual([groups.get(11).known,groups.get(11).maxed],[1,1])
})

test('DLC filtering retains ancestors and removes empty branches and search hits',()=>{
  const {root,groups,search}=graph(true)
  assert.deepEqual(root.members,[230])
  assert.deepEqual(root.children,[10])
  assert.deepEqual(groups.get(10).keys,[])
  assert.deepEqual(groups.get(10).children,[11])
  assert.ok(!groups.has(20))
  assert.deepEqual([root.known,root.maxed],[1,1])
  assert.equal(search('Fox','all').matches.size,0)
})

test('search combines normalized names, codes, bilingual ancestors, exact IDs and state',()=>{
  const {search}=graph()
  const result=search('  ＣＲＥＡＴＵＲＥＳ   鸟类 black FLAG_RAVEN ','all')
  assert.deepEqual([...result.matches],[230])
  assert.deepEqual(result.counts,new Map([[0,1],[10,1],[11,1]]))
  assert.deepEqual([...search('#23','all').matches],[23])
  assert.deepEqual([...search('生物 birds','missing').matches],[31])
  for(const [status,keys] of Object.entries({learned:[23,230],missing:[31,41],partial:[23],max:[230]}))
    assert.deepEqual([...search('',status).matches],keys,status)
})

test('new entries must be both learned and unread within the current results',()=>{
  const unread=new Set([230,31,41])
  assert.equal(graph().search('','new').matches.size,0)
  const {search}=graph(false,unread)
  assert.deepEqual([...search('','new').matches],[230])
  assert.deepEqual(search('Owl','new').counts,new Map([[0,0]]))
  assert.deepEqual([...graph(true,unread).search('Birds','new').matches],[230])
})

test('invalid parents, cycles and duplicate knowledge keys are rejected',()=>{
  const build=patch=>knowledgeGraph({...tree,groups:{...tree.groups,11:{...tree.groups[11],...patch}}},limits,names,levels,dlc)
  assert.throws(()=>build({parent:20}),/Invalid knowledge group #11/)
  assert.throws(()=>build({children:[10]}),/Invalid knowledge group #10/)
  assert.throws(()=>build({keys:[23]}),/Duplicate knowledge key #23/)
})

test('ranges include both ends in display order and never cross a group or locked entry',()=>{
  const rows=[23,230,31,41,42].map((key,i)=>({key,group:i===4?20:10,editable:i!==2}))
  assert.deepEqual(knowledgeRange(rows,1,0),[23,230])
  assert.deepEqual(knowledgeRange(rows,0,0),[23])
  for(const [a,b] of [[0,3],[2,2],[3,4],[-1,0],[4,5],[0.5,1],[0,1.5]])
    assert.deepEqual(knowledgeRange(rows,a,b),[])
})

test('batch actions keep selection order and exclude entries already in the requested state',()=>{
  const keys=[41,230,23,31]
  assert.deepEqual(knowledgeChanges(keys,'learn',levels,limits),[41,31])
  assert.deepEqual(knowledgeChanges(keys,'max',levels,limits),[41,23,31])
  assert.deepEqual(knowledgeChanges(keys,'forget',levels,limits),[230,23])
  assert.deepEqual(knowledgeChanges(keys,'unknown',levels,limits),[])
})

for(const mode of ['','expansion/']){
  const file=name=>new URL('../'+mode+'catalog/'+name+'.json',import.meta.url)
  const read=name=>JSON.parse(readFileSync(file(name)))
  const skip=['knowledge','knowledge-groups','knowledge-hidden'].some(name=>!existsSync(file(name)))
  test((mode?'expansion':'base')+' journal and hidden trees cover every named key exactly once',{skip},()=>{
    const names=read('knowledge'),keys=Object.keys(names).map(Number),seen=new Set()
    const limits=Object.fromEntries(keys.map(key=>[key,1]))
    for(const name of ['knowledge-groups','knowledge-hidden']){
      const db=read(name),{root,groups,paths,search}=knowledgeGraph(db,limits,names,{},new Set())
      assert.deepEqual(root.children,db.roots)
      assert.equal(groups.size,Object.keys(db.groups).length+1)
      for(const [id,group] of Object.entries(db.groups))
        assert.deepEqual(groups.get(+id)?.members,group.members,name+' group '+id)
      assert.deepEqual(Object.fromEntries(paths),db.paths)
      assert.deepEqual([...search('','all').matches],root.members)
      for(const key of root.members){
        assert.ok(!seen.has(key),'duplicate key '+key)
        seen.add(key)
      }
    }
    assert.deepEqual(seen,new Set(keys))
  })
}

test('tabs stay on one row at exact fit, before measurement and for a single wide tab',()=>{
  assert.equal(tabSplit([],100),0)
  assert.equal(tabSplit([120],100),1)
  assert.equal(tabSplit([60,40],0),2)
  assert.equal(tabSplit([50.5,40],95.5,5),2)
  assert.equal(tabSplit([50.5,40],95,5),1)
})

test('overflow balances measured row widths including gaps even when both rows overflow',()=>{
  assert.equal(tabSplit([160,50,50,50],165,5),1)
  assert.equal(tabSplit([50,50,50,160],165,5),3)
  assert.equal(tabSplit([100,8,46,46],90),1)
  assert.equal(tabSplit([100,8,46,46],90,10),2)
  assert.equal(tabSplit([60,60,60],120),1)
})
