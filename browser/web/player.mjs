// Rendering and command transport only. No JavaScript economy, crafting, NPC, or movement simulation.
const $=id=>document.getElementById(id), cap=s=>s.charAt(0).toUpperCase()+s.slice(1);
const colors={wood:'#96754c',clay:'#b5755c',straw:'#d4bc6d',stone:'#99a19b',brick:'#bb684c',plank:'#bba06b'};
const tf=n=>String(Math.floor(n/60)).padStart(2,'0')+':'+String(Math.floor(n%60)).padStart(2,'0');
let api,state,paused=false,speed=1,testing=false,acc=0,last=performance.now(),lastPaint=0,uiMsg='';
const number=()=>Math.min(12,Math.max(1,Math.trunc(Number($('qty').value)||1)));
function say(t,ok=true){$('message').textContent=t;$('message').className=ok?'ok':'error';uiMsg=t;}
function makeButton(text,fn,disabled=false,primary=false){const b=document.createElement('button');b.textContent=text;b.disabled=disabled;b.className=primary?'primary':'';b.addEventListener('click',fn);return b}
function command(action,target,n=number()){
  if(testing)return;
  try{const r=JSON.parse(api.PlayerAct(state.player.lastCommand+1,action,target,n));state=r.state;say(r.message,r.ok);paint();}
  catch(e){halt(e);}
}
function travel(id){command('travel',id,1);}
function halt(e){paused=true;testing=false;$('boot').hidden=false;$('boot').textContent='Engine error: '+String(e);$('pause').textContent='Resume';console.error(e);}
function renderMap(){
  const canvas=$('map'),wrap=$('mapwrap'),rect=wrap.getBoundingClientRect(),dpr=Math.min(devicePixelRatio||1,2);
  if(!rect.width||!rect.height)return;
  canvas.width=Math.round(rect.width*dpr);canvas.height=Math.round(rect.height*dpr);
  const ctx=canvas.getContext('2d');ctx.scale(dpr,dpr);const w=rect.width,h=rect.height;
  const xy=(x,z)=>[(x+22)/44*w,(z+16.5)/33*h];
  ctx.fillStyle='#344638';ctx.fillRect(0,0,w,h);
  // A diagrammatic, original top-down map; the C# snapshot is the only state.
  for(let i=0;i<160;i++){const x=(i*73.21%101)/101*w,z=(i*37.17%97)/97*h;ctx.fillStyle=i%3?'#42523c':'#2a3c30';ctx.fillRect(x,z,2.5,2.5);}
  const path=(points,wide,color)=>{ctx.beginPath();points.forEach(([x,z],i)=>{const [a,b]=xy(x,z);i?ctx.lineTo(a,b):ctx.moveTo(a,b)});ctx.lineCap='round';ctx.lineJoin='round';ctx.lineWidth=wide;ctx.strokeStyle=color;ctx.stroke()};
  for(const p of state.places.filter(p=>p.id!=='market'))path([[-3,1], [p.x,1], [p.x,p.z]],Math.max(4,w*.015),'#6e7050');
  function circle(x,z,r,color,stroke){const [a,b]=xy(x,z);ctx.beginPath();ctx.arc(a,b,r,0,Math.PI*2);ctx.fillStyle=color;ctx.fill();if(stroke){ctx.lineWidth=1.5;ctx.strokeStyle=stroke;ctx.stroke()}}
  for(const x of [-18,-16,-14,-12])for(const z of [-14,-12,-10])circle(x,z,Math.max(4,w*.014),'#1d392d','#52744a');
  for(const p of state.places.filter(p=>p.kind==='resource')){const [a,b]=xy(p.x,p.z);ctx.fillStyle=p.id==='clay'?'#a26c4f':'#b2a15b';ctx.fillRect(a-w*.045,b-h*.045,w*.09,h*.09);ctx.strokeStyle='#cab879';ctx.strokeRect(a-w*.045,b-h*.045,w*.09,h*.09)}
  const [mx,mz]=xy(-3,1);ctx.fillStyle='#776144';ctx.fillRect(mx-w*.048,mz-h*.042,w*.096,h*.084);ctx.fillStyle='#bda875';ctx.fillRect(mx-w*.044,mz-h*.037,w*.088,h*.025);
  for(const job of state.jobs){const [x,y]=xy(job.x,job.z),bw=4.5/44*w,bh=3.7/33*h;ctx.fillStyle=job.complete?'#ab8760':'#513f33';ctx.fillRect(x-bw/2,y-bh/2,bw,bh);ctx.strokeStyle=state.offer?.siteId===job.id?'#efd089':'#987a5e';ctx.lineWidth=2;ctx.strokeRect(x-bw/2,y-bh/2,bw,bh);if(job.complete){ctx.fillStyle='#965f49';ctx.beginPath();ctx.moveTo(x-bw/2-2,y-bh/2);ctx.lineTo(x,y-bh/2-7);ctx.lineTo(x+bw/2+2,y-bh/2);ctx.lineTo(x+bw/2,y+bh/2);ctx.lineTo(x-bw/2,y+bh/2);ctx.closePath();ctx.fill();ctx.strokeStyle='#6f4438';ctx.beginPath();ctx.moveTo(x,y-bh/2-7);ctx.lineTo(x,y+bh/2);ctx.stroke();}else{ctx.fillStyle='#d6bd83';ctx.fillRect(x-bw/2,y+bh/2-3,bw*job.done/job.total,3);}}
  for(const a of state.agents)circle(a.x,a.z,Math.max(3,w*.005),a.color,'#142319');
  circle(state.player.x,state.player.z,Math.max(8,w*.011),'#f8d489','#1a221c');circle(state.player.x,state.player.z,Math.max(3,w*.003),'#fff5ce');
  const labels=$('maplabels');const known=new Map([...labels.children].map(el=>[el.dataset.id,el]));
  for(const p of state.places){let b=known.get(p.id);if(!b){b=makeButton(p.name,()=>travel(p.id));b.className='maplabel';b.dataset.id=p.id;labels.append(b);}known.delete(p.id);b.textContent=p.name;b.style.left=(p.x+22)/44*100+'%';b.style.top=(p.z+16.5)/33*100+'%';b.classList.toggle('available',p.id===state.offer?.target);b.classList.toggle('near',p.near);b.disabled=testing||state.player.busy;}
  for(const el of known.values())el.remove();
}
function paint(){
  const p=state.player,o=state.offer; $('housing').textContent=state.housing+'/'+state.population;$('projects').textContent=state.completed+'/'+state.desired;$('credits').textContent=p.credits;$('time').textContent=tf(state.time);$('ticks').textContent=state.tick.toLocaleString();$('worldstate').textContent=state.population+' villagers · '+state.placed+' pieces placed';$('pause').textContent=paused?'Resume':'Pause';
  $('practice').textContent=p.practice;$('contribution').textContent=p.contribution;$('merchant').textContent=state.merchant.brick+' at '+state.merchant.price+' c each';$('creditledger').textContent=state.creditTotal+' total · '+state.treasury+' treasury';$('stock').textContent=state.stock.brick+' bricks';$('audit').textContent=state.audit.ok?'Material ledger balanced':'Material ledger FAILED';$('audit').className=state.audit.ok?'ok':'error';$('ledger').textContent=state.audit.detail.map(r=>cap(r.material)+': '+r.total+' / '+r.expected+(r.ok?' ✓':' !')).join(' · ');
  $('where').textContent=p.state+(p.busy?' · '+(p.workTicks*.2).toFixed(1)+'s remaining':'');
  $('inventory').replaceChildren(...Object.entries(p.inventory).map(([m,n])=>{const div=document.createElement('div');div.className='item';const sw=document.createElement('i');sw.style.background=colors[m];const l=document.createElement('span');l.textContent=cap(m);const v=document.createElement('strong');v.textContent=n;div.append(sw,l,v);return div}));
  const busy=p.busy||p.traveling||testing;const near=id=>state.places.some(x=>x.id===id&&x.near);const oa=$('offeractions');oa.replaceChildren();
  if(o){$('offer').replaceChildren();const b=document.createElement('strong');b.textContent='Brick shortage · '+state.jobs.find(j=>j.id===o.siteId)?.kind+' '+o.siteId;const info=document.createElement('p');info.textContent=o.quantity+' needed · '+o.pay+' credits per accepted brick';info.className='subline';$('offer').append(b,info);
    oa.append(makeButton('Travel to delivery site',()=>travel(o.target),testing||p.busy));
    oa.append(makeButton('Deliver bricks',()=>command('deliver',o.target),busy||!near(o.target)||p.inventory.brick===0,true));
  }else $('offer').textContent=state.completed===state.desired?'All current building needs fulfilled.':'No uncommitted brick shortage right now.';
  const actions=$('actions');actions.replaceChildren(
    makeButton(near('clay')?'Gather clay':'Travel to clay bank',()=>near('clay')&&!p.traveling?command('gather','clay'):travel('clay'),testing||p.busy),
    makeButton(near('straw')?'Gather straw':'Travel to straw field',()=>near('straw')&&!p.traveling?command('gather','straw'):travel('straw'),testing||p.busy),
    makeButton(near('bench')?'Craft bricks · '+state.recipe.inputs.clay+' clay + '+state.recipe.inputs.straw+' straw':'Travel to brick bench',()=>near('bench')&&!p.traveling?command('craft','bench'):travel('bench'),testing||p.busy),
    makeButton(near('market')?'Buy bricks · '+state.merchant.price+' credits each':'Travel to market',()=>near('market')&&!p.traveling?command('buy','market'):travel('market'),testing||p.busy));
  $('builds').replaceChildren(...state.jobs.map(j=>{const el=document.createElement('div');el.style.marginTop='12px';const name=document.createElement('div');name.textContent=j.kind+' '+j.id+' · '+j.done+'/'+j.total+(j.complete?' · Complete':'');const bar=document.createElement('div');bar.className='progress';const fill=document.createElement('i');fill.style.width=(j.done/j.total*100)+'%';bar.append(fill);el.append(name,bar);return el}));
  $('log').replaceChildren(...state.events.map(e=>{const li=document.createElement('li'),tm=document.createElement('time'),s=document.createElement('span');tm.textContent=tf(e.time);s.textContent=e.text;li.append(tm,s);return li}));
  for(const id of ['pause','one','batch','longbatch','reset'])$(id).disabled=testing;
  for(const b of document.querySelectorAll('[data-speed]')){b.disabled=testing;b.classList.toggle('active',Number(b.dataset.speed)===speed);}
  renderMap();
}
function frame(now){
  const elapsed=Math.min(.2,(now-last)/1000);last=now;
  if(!paused&&!testing){acc+=elapsed*speed;const ticks=Math.min(100,Math.floor(acc/.2));if(ticks>0){acc-=ticks*.2;try{state=JSON.parse(api.AdvancePlayer(ticks));if(now-lastPaint>=100){paint();lastPaint=now;}}catch(e){halt(e)}}}
  requestAnimationFrame(frame);
}
async function batch(total){
  if(testing)return;paused=true;testing=true;paint();let executed=0,engineMs=0;const start=performance.now();
  try{while(executed<total){const r=JSON.parse(api.BatchPlayer(Math.min(1000,total-executed)));if(r.executed<=0)throw Error('No tick progress');executed+=r.executed;engineMs+=r.elapsedMs;state=r.state;$('test-output').textContent=executed.toLocaleString()+' / '+total.toLocaleString()+' ticks';await new Promise(r=>setTimeout(r,0));}
    $('test-output').textContent=executed.toLocaleString()+' exact ticks · '+(executed/Math.max(.001,engineMs/1000)).toLocaleString(undefined,{maximumFractionDigits:0})+' ticks/s engine · '+((performance.now()-start)/1000).toFixed(2)+'s elapsed · '+(state.audit.ok?'PASS':'FAIL');
  }catch(e){halt(e)}finally{testing=false;paint();}
}
try{
  const {dotnet}=await import('./_framework/dotnet.js');
  const {getAssemblyExports,getConfig,runMain}=await dotnet.create();
  api=(await getAssemblyExports(getConfig().mainAssemblyName)).Lute.Browser.Program;await runMain();
  state=JSON.parse(api.ResetPlayer());$('boot').hidden=true;$('game').hidden=false;
  $('pause').onclick=()=>{paused=!paused;acc=0;paint()};
  for(const b of document.querySelectorAll('[data-speed]'))b.onclick=()=>{speed=Number(b.dataset.speed);acc=0;paint()};
  $('one').onclick=()=>batch(1);$('batch').onclick=()=>batch(1000);$('longbatch').onclick=()=>batch(10000);
  $('reset').onclick=()=>{state=JSON.parse(api.ResetPlayer());paused=false;acc=0;$('test-output').textContent='';say('World restarted.');paint()};
  window.addEventListener('resize',()=>renderMap());
  paint();last=performance.now();requestAnimationFrame(frame);
}catch(e){halt(e);$('boot').textContent='C# runtime did not initialize. No JavaScript gameplay fallback. '+String(e)}
