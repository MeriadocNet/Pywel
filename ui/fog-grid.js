// Coordinates in this module are metres east and south of the map's northwest corner.
// The map edges run through grid cells. The first in-bounds cell centre is (1, 9).
export const CELL=10
export let SIDE, WORLD, BYTES, WEST, NORTH
let pitch
// Match Editor/MapExtent.cs. Both crops begin at the same offset within a byte.
export function setMapExtent(dlc){
  WEST=dlc?-14830:-13550
  NORTH=dlc?4940:4300
  SIDE=dlc?2160:1200
  WORLD=SIDE*CELL
  pitch=SIDE/8
  BYTES=SIDE*pitch
}
setMapExtent(false)
export const blank=()=>new Uint8Array(BYTES)
export const clamp=(n,lo,hi)=>Math.min(hi,Math.max(lo,n))
export const offsetX=-4, offsetY=4

export function originalGrid(overlay,t=zh=>zh){
  const source=atob(overlay), result=blank()
  const sourcePitch=pitch+3
  if(source.length!==(SIDE+24)*sourcePitch)throw Error(t('迷雾数据尺寸不匹配。','The fog data has the wrong dimensions.'))
  for(let row=0,at=0;row<SIDE;row++){
    // Skip 12 rows and 11 bits of halo.
    let from=(row+12)*sourcePitch+1
    for(let j=0;j<pitch;j++,from++)
      result[at++]=source.charCodeAt(from)>>>3 | source.charCodeAt(from+1)<<5
  }
  return result
}

export function encodeDelta(before,after){
  let s=''
  const chunk=new Uint8Array(12000)
  for(let o=0;o<BYTES;o+=chunk.length){
    const count=Math.min(chunk.length,BYTES-o)
    for(let i=0;i<count;i++)chunk[i]=before[o+i]^after[o+i]
    s+=String.fromCharCode(...chunk.subarray(0,count))
  }
  return btoa(s)
}

export function paint(bits,at,mask,operation){
  if(operation==='remove')bits[at]|=mask      // Set visibility to remove fog.
  else if(operation==='add')bits[at]&=~mask
  else bits[at]^=mask
}

export function segment(a,b,radius,visit,points,travel,unknown){
  const dx=b.x-a.x,dy=b.y-a.y,length=dx*dx+dy*dy,r2=radius*radius
  function inside(x,y){
    const u=x-a.x,v=y-a.y
    const dot=u*dx+v*dy
    if(dot<=0)return u*u+v*v<=r2
    if(dot>=length)return (x-b.x)**2+(y-b.y)**2<=r2
    return (u*dy-v*dx)**2<=r2*length
  }
  const x0=Math.max(0,Math.ceil((Math.min(a.x,b.x)-radius-1)/CELL))
  const x1=Math.min(SIDE-1,Math.floor((Math.max(a.x,b.x)+radius-1)/CELL))
  const y0=Math.max(0,Math.ceil((Math.min(a.y,b.y)-radius-9)/CELL))
  const y1=Math.min(SIDE-1,Math.floor((Math.max(a.y,b.y)+radius-9)/CELL))
  for(let y=y0;y<=y1;y++)for(let x=x0;x<=x1;x++){
    if(inside(x*CELL+1,y*CELL+9))visit(y*pitch+(x>>3),1<<(x&7))
  }
  if(points)for(const p of points){
    if(!p.done&&inside(p.x,p.y)){
      if(p.key)travel.add(p.key)
      else unknown.add(p.id)
    }
  }
}

// A self-crossing stroke affects each cell once, even with sparse pointer events.
export function stroke(bits,operation,radius,start,points,travel,unknown,covered=blank()){
  let last=start
  const mark=(index,mask)=>{
    if(covered[index]&mask)return
    covered[index]|=mask
    paint(bits,index,mask,operation)
  }
  function extend(p){
    segment(last,p,radius,mark,points,travel,unknown)
    last=p
  }
  extend(start)
  return extend
}

export function combine(dest,layer,op){
  if(op==='subtract'){for(let i=0;i<BYTES;i++)dest[i]&=~layer[i]}
  else if(op==='intersect'){for(let i=0;i<BYTES;i++)dest[i]&=layer[i]}
  else if(op==='xor'){for(let i=0;i<BYTES;i++)dest[i]^=layer[i]}
  else {for(let i=0;i<BYTES;i++)dest[i]|=layer[i]}
}

// Convert each layer directly from its vector image at the final save-grid scale.
// Keep bitmaps out of the undo history. Only the current transforms need a cache.
export function maskRenderer(){
  const canvas=document.createElement('canvas')
  canvas.width=canvas.height=SIDE
  const ctx=canvas.getContext('2d',{willReadFrequently:true})
  const cache=new Map()
  function raster(l){
    const angle=l.rotation*Math.PI/180,cos=Math.abs(Math.cos(angle)),sin=Math.abs(Math.sin(angle))
    const w=l.w/CELL,h=l.h/CELL,cx=(l.x-offsetX)/CELL,cy=(l.y-offsetY)/CELL
    const rx=(cos*w+sin*h)/2,ry=(sin*w+cos*h)/2
    const left=Math.max(0,Math.floor(cx-rx)),top=Math.max(0,Math.floor(cy-ry))
    const width=Math.min(SIDE,Math.ceil(cx+rx))-left,height=Math.min(SIDE,Math.ceil(cy+ry))-top
    const bits=blank()
    if(width<1||height<1)return bits
    ctx.clearRect(left,top,width,height)
    ctx.save()
    ctx.translate(cx,cy)
    ctx.rotate(angle)
    ctx.scale(w,h)
    ctx.drawImage(l.image,-.5,-.5,1,1)
    ctx.restore()
    const pixels=ctx.getImageData(left,top,width,height).data
    let p=0
    for(let y=top;y<top+height;y++)for(let x=left;x<left+width;x++,p+=4){
      const alpha=pixels[p+3]
      if(!alpha)continue
      const lum=(pixels[p]*.2126+pixels[p+1]*.7152+pixels[p+2]*.0722)/255
      const ink=l.channel==='alpha'?alpha:alpha*(l.channel==='dark'?1-lum:lum)
      if(ink>=127.5)bits[y*pitch+(x>>3)]|=1<<(x&7)
    }
    return bits
  }
  return layers=>{
    for(const old of cache.keys())if(!layers.includes(old))cache.delete(old)
    let union=null
    for(const layer of layers){
      if(layer.hidden)continue
      if(!cache.has(layer))cache.set(layer,raster(layer))
      const bits=cache.get(layer)
      if(!union)union=bits.slice()
      else combine(union,bits,layer.blend)
    }
    return union
  }
}

const weight=Uint8Array.from({length:256},(_,n)=>n.toString(2).replaceAll('0','').length)
export function composite(original,painted,mask,operation){
  let added=0,removed=0,footprint=0
  const result=painted.slice()
  for(let i=0;i<BYTES;i++){
    if(mask){
      paint(result,i,mask[i],operation)
      footprint+=weight[mask[i]]
    }
    added+=weight[original[i]&~result[i]]
    removed+=weight[result[i]&~original[i]]
  }
  return {result,added,removed,footprint}
}

// Visibility, change colours and selection share exactly the same samples as the writer.
export function previewCanvas(){
  const canvas=document.createElement('canvas')
  canvas.width=canvas.height=SIDE
  const ctx=canvas.getContext('2d'),image=ctx.createImageData(SIDE,SIDE)
  const rgba=new Uint32Array(image.data.buffer)
  return (original,result,mask,highlight,mode='shadow')=>{
    for(let i=0,p=0;i<BYTES;i++){
      const after=result[i],diff=highlight?(original[i]^after):0,selected=highlight&&mask?mask[i]:0
      for(let bit=1;bit<=128;bit*=2){
        const visible=after&bit
        rgba[p++]=!visible&&mode==='cover'?(selected&bit?0xffaaaaaa:diff&bit?0xff939393:0xff767676)
          :diff&bit?(visible?0x6934b5ff:0xcaaf5b2b)
          :selected&bit?(visible?0x3cf1e7cf:0xac67574b)
          :visible||mode==='off'?0:0x80291c12
      }
    }
    ctx.putImageData(image,0,0)
    return canvas
  }
}
