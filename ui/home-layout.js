// Coordinates remain in the units used in the house record. Prefabs use world
// space. Free construction uses plot-local metres, with +Z at the top.
export function frameFor(rows,free){
  if(free||!rows.length)return {x:0,z:0,w:32,h:28}
  const xs=rows.map(o=>o.x),zs=rows.map(o=>o.z)
  const [l,r,b,t]=[Math.min(...xs),Math.max(...xs),Math.min(...zs),Math.max(...zs)]
  return {x:(l+r)/2,z:(b+t)/2,w:Math.max(10,r-l+4),h:Math.max(10,t-b+4)}
}
export function zoomAt(frame,at,wheel){
  const zoom=Math.min(12,Math.max(.6,frame.zoom*Math.exp(-wheel*.0015)))
  return {...frame,zoom,x:at.x+(frame.x-at.x)*frame.zoom/zoom,z:at.z+(frame.z-at.z)*frame.zoom/zoom}
}
export function placedAt(p,free,step){
  const snap=(v,limit)=>{const r=step?Math.round(v/step)*step:v
    return +((free?Math.min(limit,Math.max(-limit,r)):r).toFixed(4))}
  return {x:snap(p.x,14),z:snap(p.z,12)}
}
// An object's ID must travel separately from the numeric WebView request ID.
export function placementArgs(row,values,free,action){
  const data={key:row.key,action}
  if(action!=='add')Object.assign(data,{index:row.index,objectId:row.id})
  if(action!=='remove'){
    for(const name of free?['x','y','z','yaw','floor']:['x','y','z','yaw']){
      const v=values[name]
      if(!Number.isFinite(v))throw new RangeError(name)
      data[name]=v
    }
  }
  return data
}
export const objectMatches=(row,key,text)=>[row?.code,row?.name,row?.en,row?.item,key].join(' ').toLowerCase().includes(text.trim().toLowerCase())

export const tileIndex=(x,z,halfW,halfH)=>(z+halfH)*halfW*2+x+halfW
export function yardGrid({halfW,halfH,paths}){
  const cells=new Uint16Array(4*halfW*halfH)
  for(const [x,z,key] of paths)cells[tileIndex(x,z,halfW,halfH)]=key
  return cells
}
export function changedTiles(before,after,{halfW,halfH}){
  const changed=[]
  for(let i=0;i<after.length;i++)if(before[i]!==after[i])
    changed.push([i%(halfW*2)-halfW,Math.floor(i/(halfW*2))-halfH,after[i]])
  return changed
}
export function paintTrail(cells,grid,from,to,width,key){
  const {halfW,halfH}=grid,dx=to.x-from.x,dz=to.z-from.z
  const steps=Math.max(1,Math.abs(dx),Math.abs(dz)),r=(width-1)/2
  for(let i=0;i<=steps;i++){
    const x=Math.round(from.x+dx*i/steps),z=Math.round(from.z+dz*i/steps)
    for(let a=x-r;a<=x+r;a++)for(let b=z-r;b<=z+r;b++){
      if(a>=-halfW&&a<halfW&&b>=-halfH&&b<halfH)cells[tileIndex(a,b,halfW,halfH)]=key
    }
  }
}
