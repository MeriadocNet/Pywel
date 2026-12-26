import {test} from 'node:test'
import assert from 'node:assert/strict'
import {watchItemPages} from '../ui/bag-paging.js'

function simulate(count,columns,height) {
  const frames = []
  let scroll,resize,disconnected=false
  globalThis.requestAnimationFrame = callback => frames.push(callback)
  globalThis.ResizeObserver = class {
    constructor(callback) {resize=callback}
    observe() {}
    disconnect() {disconnected=true}
  }
  let drawn = Math.min(count,120)
  const viewport = {
    clientWidth:columns*110,clientHeight:height,isConnected:true,scrollTop:0,
    get scrollHeight(){return Math.max(this.clientHeight, Math.ceil(drawn/columns)*130)},
    addEventListener(event,fn){if(event==='scroll')scroll=fn}
  }
  const fill = watchItemPages(viewport,()=>drawn<count,()=>{drawn=Math.min(count,drawn+100)})
  const flush = () => {
    let limit=100
    while (frames.length) {
      assert.ok(--limit>0,'loading did not stop')
      assert.equal(frames.length,1,'duplicate frame scheduled')
      frames.shift()()
    }
  }
  fill()
  return {viewport,flush,get drawn(){return drawn}, get disconnected(){return disconnected},
    resize(h){viewport.clientHeight=h;resize()},
    scroll(){viewport.scrollTop=viewport.scrollHeight-viewport.clientHeight;scroll()},
    filter(n){count=n;drawn=Math.min(count,120);viewport.scrollTop=0;fill()}
  }
}
test('a first batch that fits without a scrollbar loads more until the grid overflows',()=>{
  const s=simulate(8400,32,2150)
  assert.equal(s.viewport.clientHeight,s.viewport.scrollHeight)
  s.flush()
  assert.ok(s.viewport.scrollHeight>s.viewport.clientHeight)
  assert.ok(s.drawn>120 && s.drawn<8400)
  const before=s.drawn
  s.scroll();s.scroll();s.flush()
  assert.ok(s.drawn>before)
})
test('window growth, an exact fit and short result sets need no wheel input',()=>{
  const s=simulate(227,12,600)
  s.flush()
  assert.equal(s.drawn,120)
  s.resize(1300);s.flush()
  assert.equal(s.drawn,220)
  s.resize(3400);s.flush()
  assert.equal(s.drawn,227)
  s.filter(2);s.flush()
  assert.equal(s.drawn,2)
  s.filter(189);s.flush()
  assert.equal(s.drawn,189)
})
test('hidden, detached and newly filtered lists do not load obsolete batches',()=>{
  const s=simulate(1000,40,0)
  s.flush()
  assert.equal(s.drawn,120)
  s.resize(2100);s.filter(0);s.flush()
  assert.equal(s.drawn,0)
  s.filter(700);s.viewport.isConnected=false;s.flush()
  assert.equal(s.drawn,120)
  s.resize(2300)
  assert.ok(s.disconnected)
})
