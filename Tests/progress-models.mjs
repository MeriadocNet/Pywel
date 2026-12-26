import {test} from 'node:test'
import assert from 'node:assert/strict'
import {objectiveGraph,sliceFlow,summarizeFlow} from '../ui/quest-graph.js'
import {frameFor,placedAt,placementArgs,zoomAt,yardGrid,changedTiles,paintTrail} from '../ui/home-layout.js'
import {filteredLife,lifeSelection,lifePage,guideBody,colorHex} from '../ui/life-model.js'

test('quest connection includes both ends, preserves order and never spans sections',()=>{
  const rows=Array.from({length:6},(_,i)=>({key:i,kind:'main',chapter:2,region:1,section:i===5?2:1,
    faction:0,completed:i===0,blocked:i===4,missions:[1,i+1],stages:[i,7],keptStages:[9]}))
  assert.deepEqual(sliceFlow(rows,4,1),rows.slice(1,5))
  assert.deepEqual(sliceFlow(rows,3,3),[rows[3]])
  for(const [a,b] of [[-1,2],[2,6],[1,5],[2.3,4]])assert.deepEqual(sliceFlow(rows,a,b),[])
  const summary=summarizeFlow(rows.slice(0,5),(_,id)=>id===1?5:0)
  assert.deepEqual(summary,{pending:rows.slice(1,5),blocked:[rows[4]],missions:4,stages:4,kept:1})
})
test('objectives include cycles and disconnected nodes once without invalid edges',()=>{
  const {nodes,links}=objectiveGraph([1,2,3,4,5],[[1,2],[2,3],[3,1],[3,1],[9,2],[4,3]])
  assert.deepEqual(nodes.map(n=>n.key).sort(),[1,2,3,4,5])
  assert.equal(links.length,4)
  assert.equal(links.filter(a=>a.primary).length,3)
})
test('plot coordinates, stable object IDs and zoom anchor',()=>{
  const row={key:271,id:'long-object-hash',index:8}
  const values={x:1,y:2,z:3,yaw:-5,floor:1}
  assert.deepEqual(placementArgs(row,values,true,'move'),{key:271,index:8,objectId:row.id,action:'move',...values})
  assert.equal('floor' in placementArgs(row,values,false,'move'),false)
  assert.throws(()=>placementArgs(row,{...values,z:NaN},true,'move'))
  assert.deepEqual(placedAt({x:773,z:-440},true,.5),{x:14,z:-12})
  const frame={...frameFor([{x:200,z:-150},{x:203,z:-152}],false),zoom:1},cursor={x:201,z:-149}
  const next=zoomAt(frame,cursor,-450)
  for(const key of ['x','z'])assert.ok(Math.abs((cursor[key]-frame[key])-(cursor[key]-next[key])*next.zoom)<1e-8)
})
test('yard strokes fill every cell, clip both borders and erase only touched cells',()=>{
  const grid={halfW:28,halfH:24,paths:[[-1,-1,18260],[27,23,18259]]}
  const before=yardGrid(grid),after=before.slice()
  paintTrail(after,grid,{x:-28,z:0},{x:27,z:0},1,18259)
  assert.equal(changedTiles(before,after,grid).length,56)
  paintTrail(after,grid,{x:27,z:23},{x:27,z:23},3,0)
  assert.deepEqual(changedTiles(before,after,grid).at(-1),[27,23,0])
  paintTrail(after,grid,{x:27,z:0},{x:-28,z:0},1,0)
  assert.deepEqual(changedTiles(before,after,grid),[[27,23,0]])
})
test('life filters and bulk operations use the full result set regardless of visible page',()=>{
  const rows=Array.from({length:121},(_,i)=>({key:i,group:'A',done:i%2===0,editable:i!==5,level:i%2===0?1:0,max:3,search:'abc '+i+' 日志'}))
  const filtered=filteredLife(rows,{group:'A',status:'open',search:'日志 ＡＢＣ'})
  assert.equal(filtered.length,59)
  assert.equal(lifePage(filtered,90).shown.length,11)
  assert.equal(lifeSelection(filtered,'learn').length,59)
  assert.equal(lifeSelection(rows,'max').length,120)
  assert.equal(lifeSelection(rows,'forget').length,61)
  assert.equal(guideBody('  {Key:Tab}\n\n\nA '),'[Tab]\n\nA')
  assert.equal(colorHex({colored:true,r:0,g:8,b:255}),'0008ff')
})
