// Negative groups are local display layers, outside the save's map actions.
export const bossGroup = -2
export const encounterGroup = -3
export const isBoss = p => p.group === bossGroup || p.group === encounterGroup
export const isWaypoint = p => p.group === 21 || p.group === 22

export function bossMarkers(points, knowledge) {
  return Object.entries(points).map(([id, p]) => ({
    id:'boss:'+id, key:Number(id), group:bossGroup, scene:p.scene, code:p.code,
    name:knowledge[id] || p.code, dlc:p.dlc, xyz:[p.x,p.y,p.z]
  }))
}

// The actor ID and a knowledge key have different namespaces. Encounter
// anchors have no per-marker completion flag and must not edit the save.
export function encounterMarkers(points, characters, english, labels) {
  return Object.entries(points).map(([stage,p])=>{
    const actor=characters[p.actor]||{}
    return {id:'battle:'+stage,group:encounterGroup,key:0,scene:'',actor:p.actor,kind:p.kind,
      code:p.code,dlc:p.dlc,xyz:[p.x,p.y,p.z],name:(english?actor.en:actor.name)||actor.en||actor.name||p.code,
      subtype:labels[p.kind],aliases:[actor.name,actor.en,p.actor,stage,p.kind,labels[p.kind]].join(' ')}
  })
}

// Only the save reader can validate the pivot and the associated challenge.
// A learned Nexus or a visible Cresset alone can be a legacy partial edit.
export function markerState(points, save) {
  const seen=new Set(save.seen), traces=new Set(save.activeTraces), stones=new Set(save.activeStones)
  const repairTraces=new Set(), repairStones=new Set()
  const records=points.map(p=>{
    const known=!!p.key && !!save.levels[p.key]
    let done=p.key ? known : seen.has(p.scene), partial=false
    if (p.group===21) {
      done=!!p.key && traces.has(p.key)
      partial=known && !done
      if (partial) repairTraces.add(p.key)
    } else if (p.group===22) {
      done=stones.has(p.scene)
      partial=seen.has(p.scene) && !done
      if (partial) repairStones.add(p.scene)
    }
    return {...p,done,partial}
  })
  return {records, repair:{traces:[...repairTraces],stones:[...repairStones]}}
}

// The brush sends knowledge keys for Nexuses and scene IDs for Cressets.
export function brushWaypoints(records, world) {
  return records.filter(p=>isWaypoint(p)&&p.u>=0&&p.u<1&&p.v>=0&&p.v<1)
    .map(p=>({x:p.u*world,y:p.v*world,key:p.group===22?p.scene:p.key,stone:p.group===22,done:p.done,id:p.id}))
}
