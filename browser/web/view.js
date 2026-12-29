(function(){
const colors={straw:'#cfb972',wood:'#936e43',clay:'#ad8062',stone:'#96958b',brick:'#a85c43',plank:'#bd9760'};
const rgb=h=>[parseInt(h.slice(1,3),16)/255,parseInt(h.slice(3,5),16)/255,parseInt(h.slice(5,7),16)/255];
const mul=(p,k)=>p.map(x=>x*k), dot=(a,b)=>a.reduce((v,x,i)=>v+x*b[i],0), sub=(a,b)=>a.map((x,i)=>x-b[i]), cross=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]], norm=a=>mul(a,1/(Math.hypot(...a)||1));
class Mesh{
 constructor(){this.v=[];}
 tri(a,b,c,color){let cr=typeof color==='string'?rgb(color):color;for(let p of [a,b,c])this.v.push(...p,...cr);}
 quad(a,b,c,d,col){this.tri(a,b,c,col);this.tri(a,c,d,col);}
 box(x,y,z,w,h,d,col,angle=0){
  const c=typeof col==='string'?rgb(col):col,si=Math.sin(angle),co=Math.cos(angle), p=(a,b,k)=>[x+a*co+k*si,y+b,z-a*si+k*co];
  const A=p(-w/2,-h/2,-d/2), B=p(w/2,-h/2,-d/2), C=p(w/2,-h/2,d/2), D=p(-w/2,-h/2,d/2), E=p(-w/2,h/2,-d/2),F=p(w/2,h/2,-d/2),G=p(w/2,h/2,d/2),H=p(-w/2,h/2,d/2);
  this.quad(A,B,F,E,mul(c,.78));this.quad(B,C,G,F,mul(c,.91));this.quad(C,D,H,G,mul(c,.69));this.quad(D,A,E,H,mul(c,.86));this.quad(E,F,G,H,mul(c,1.12));this.quad(A,D,C,B,mul(c,.53));
 }
 cone(x,y,z,r,h,col,n=7){let c=rgb(col);for(let i=0;i<n;i++){let a=i*2*Math.PI/n,b=(i+1)*2*Math.PI/n;this.tri([x+Math.cos(a)*r,y,z+Math.sin(a)*r],[x+Math.cos(b)*r,y,z+Math.sin(b)*r],[x,y+h,z],mul(c,.84+.22*Math.cos(a-.6)));}}
 roof(x,y,z,w,d,h,col){let c=rgb(col),a=[x-w/2,y,z-d/2],b=[x+w/2,y,z-d/2],e=[x+w/2,y,z+d/2],f=[x-w/2,y,z+d/2],ridge1=[x-w/2,y+h,z],ridge2=[x+w/2,y+h,z];this.quad(a,b,ridge2,ridge1,mul(c,1.05));this.quad(f,e,ridge2,ridge1,mul(c,.78));this.tri(a,f,ridge1,mul(c,.72));this.tri(b,e,ridge2,mul(c,.88));}
 data(){return new Float32Array(this.v);}
}
function shader(gl,type,source){const s=gl.createShader(type);gl.shaderSource(s,source);gl.compileShader(s);if(!gl.getShaderParameter(s,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(s));return s;}
class VillageView{
 constructor(canvas,labels,sim){this.canvas=canvas;this.labels=labels;this.sim=sim;this.yaw=.60;this.pitch=.78;this.distance=49;this.target=[0,0,0];this.cameraMode='orbit';this.player={x:0,z:16,yaw:Math.PI,pitch:0};this.selected=null;this.showLabels=true;this.gl=canvas.getContext('webgl',{antialias:true,alpha:false});if(!this.gl)throw Error('WebGL unavailable');
 const gl=this.gl,p=gl.createProgram();gl.attachShader(p,shader(gl,gl.VERTEX_SHADER,`attribute vec3 pos;attribute vec3 color;uniform vec3 eye,right,up,forward;uniform vec2 scale;varying vec3 vcol;varying float dep;void main(){vec3 d=pos-eye;float z=dot(d,forward);gl_Position=vec4(dot(d,right)*scale.x,dot(d,up)*scale.y,z*1.003-.24,z);vcol=color;dep=z;}`));gl.attachShader(p,shader(gl,gl.FRAGMENT_SHADER,`precision mediump float;varying vec3 vcol;varying float dep;void main(){float fog=smoothstep(45.,115.,dep);gl_FragColor=vec4(mix(vcol,vec3(.70,.76,.68),fog),1.);}`));gl.linkProgram(p);if(!gl.getProgramParameter(p,gl.LINK_STATUS))throw Error(gl.getProgramInfoLog(p));gl.useProgram(p);this.p=p;this.u={};for(let name of ['eye','right','up','forward','scale'])this.u[name]=gl.getUniformLocation(p,name);this.pos=gl.getAttribLocation(p,'pos');this.col=gl.getAttribLocation(p,'color');this.staticBuffer=gl.createBuffer();this.dynamicBuffer=gl.createBuffer();this.nStatic=0;this.stamp='';gl.enable(gl.DEPTH_TEST);this.keys={};this.projected=[];
 this.input();this.resize();
 }
 resize(){let r=this.canvas.getBoundingClientRect(),d=Math.min(devicePixelRatio||1,1.6);this.w=r.width;this.h=r.height;this.canvas.width=Math.round(r.width*d);this.canvas.height=Math.round(r.height*d);this.gl.viewport(0,0,this.canvas.width,this.canvas.height);}
 input(){let c=this.canvas;let down=null;c.addEventListener('pointerdown',e=>{down={x:e.clientX,y:e.clientY,startX:e.clientX,startY:e.clientY};c.setPointerCapture(e.pointerId);});c.addEventListener('pointermove',e=>{if(!down)return;let dx=e.clientX-down.x,dy=e.clientY-down.y;down.x=e.clientX;down.y=e.clientY;if(this.cameraMode==='orbit'){this.yaw-=dx*.008;this.pitch=Math.max(.27,Math.min(1.36,this.pitch+dy*.007));}else{this.player.yaw-=dx*.005;this.player.pitch=Math.max(-.9,Math.min(.9,this.player.pitch-dy*.005));}});c.addEventListener('pointerup',e=>{if(down&&Math.hypot(e.clientX-down.startX,e.clientY-down.startY)<5){let hit=this.projected.map(a=>({...a,d:Math.hypot(a.x-e.clientX,a.y-e.clientY)})).sort((a,b)=>a.d-b.d)[0];if(hit&&hit.d<32)this.onSelect?.(hit.id);}down=null;});c.addEventListener('wheel',e=>{e.preventDefault();if(this.cameraMode==='orbit')this.distance=Math.max(15,Math.min(95,this.distance*Math.exp(e.deltaY*.001)));},{passive:false});window.addEventListener('resize',()=>this.resize());window.addEventListener('keydown',e=>{if(['w','a','s','d','ArrowUp','ArrowDown','ArrowLeft','ArrowRight'].includes(e.key)){this.keys[e.key.toLowerCase()]=true;if(this.cameraMode==='walk')e.preventDefault();}});window.addEventListener('keyup',e=>{this.keys[e.key.toLowerCase()]=false;});window.addEventListener('blur',()=>{this.keys={};});}
 resetCamera(){this.yaw=.60;this.pitch=.78;this.distance=49;this.target=[0,0,0];this.player={x:0,z:16,yaw:Math.PI,pitch:0};}
 focus(j){this.cameraMode='orbit';this.target=[j.x,1,j.z];this.distance=19;}
 updatePlayer(dt){if(this.cameraMode!=='walk')return;let p=this.player, f=[Math.sin(p.yaw),Math.cos(p.yaw)],r=[-f[1],f[0]],fw=(this.keys.w||this.keys.arrowup?1:0)-(this.keys.s||this.keys.arrowdown?1:0),sw=(this.keys.d||this.keys.arrowright?1:0)-(this.keys.a||this.keys.arrowleft?1:0),s=4.2*dt/(Math.hypot(fw,sw)||1);
 let nx=Math.max(-24,Math.min(24,p.x+(fw*f[0]+sw*r[0])*s)),nz=Math.max(-23,Math.min(23,p.z+(fw*f[1]+sw*r[1])*s));let blocked=(x,z)=>this.sim.jobs.some(j=>j.done>28&&Math.abs(x-j.x)<2.6&&Math.abs(z-j.z)<2.3);
 if(!blocked(nx,p.z))p.x=nx;if(!blocked(p.x,nz))p.z=nz;}
 camera(){let eye,forward;if(this.cameraMode==='orbit'){let c=Math.cos(this.pitch);eye=[this.target[0]+Math.sin(this.yaw)*c*this.distance,this.target[1]+Math.sin(this.pitch)*this.distance,this.target[2]+Math.cos(this.yaw)*c*this.distance];forward=norm(sub(this.target,eye));}else{let p=this.player;eye=[p.x,1.65,p.z];forward=[Math.sin(p.yaw)*Math.cos(p.pitch),Math.sin(p.pitch),Math.cos(p.yaw)*Math.cos(p.pitch)];}
 let right=norm(cross(forward,[0,1,0])),up=cross(right,forward);let sy=1/Math.tan((this.cameraMode==='orbit'?52:69)*Math.PI/360),sx=sy/(this.w/this.h);return{eye,forward,right,up,scale:[sx,sy]};}
 project(p,c){let d=sub(p,c.eye),z=dot(d,c.forward);if(z<.2)return null;let x=dot(d,c.right)*c.scale[0]/z,y=dot(d,c.up)*c.scale[1]/z;if(Math.abs(x)>1.1||Math.abs(y)>1.1)return null;return{x:(x+1)*this.w/2,y:(1-y)*this.h/2,z};}
 world(){let m=new Mesh(),seed=429;const rng=()=>{seed=(1664525*seed+1013904223)>>>0;return seed/4294967296;};
 m.box(0,-.22,0,120,.4,120,'#778c50');for(let x=-28;x<30;x+=3)for(let z=-27;z<28;z+=3){let v=.89+rng()*.21;m.box(x,-.055,z,3,.055,3,mul(rgb('#859755'),v));}
 // Winding roads and a stream running alongside the settlement.
 m.box(0,.002,0,3.4,.018,38,'#b0a182');m.box(0,.004,0,34,.02,3.1,'#b9a784');m.box(-8,.006,7,2,.024,13,'#b9a784');m.box(-12,.006,7,9,.024,2.1,'#ad9b7a');m.box(0,.005,-5.5,20,.019,1.6,'#b5a283');
 m.box(27,.001,0,7,.015,100,'#769995');m.box(27,.012,2,5.5,.018,100,'#739f9e');
 for(let i=0;i<68;i++){let x=(rng()-.5)*63,z=(rng()-.5)*63;if(Math.abs(x)<20&&Math.abs(z)<19||x>23&&x<31)continue;let s=.65+rng()*.9;m.box(x,.83*s,z,.23*s,1.65*s,.23*s,'#72543a');m.cone(x,.75*s,z,1.15*s,2.1*s,'#4e7545',7);m.cone(x,1.65*s,z,.9*s,2.1*s,'#608648',7);}
 // Resource locations, with visible finite stock.
 const s=this.sim.sources;
 for(let i=0;i<Math.ceil(s.wood.n/16);i++){let x=s.wood.x+(i%4)*1.18-1.7,z=s.wood.z+Math.floor(i/4)*1.25-1.4;m.box(x,.73,z,.28,1.46,.28,'#705239');m.cone(x,.7,z,.95,2.4,'#47734a');m.cone(x,1.45,z,.68,1.9,'#587f4c');}
 m.box(s.clay.x,-.005,s.clay.z,5,.045,4,'#997454');for(let i=0;i<Math.min(20,Math.ceil(s.clay.n/120));i++){let x=s.clay.x+(i%5)*.7-1.5,z=s.clay.z+Math.floor(i/5)*.65-1.1;m.box(x,.16,z,.65,.30,.62,'#b18666',i*.35);}
 m.box(s.straw.x,.002,s.straw.z,5,.04,4,'#aa9852');for(let i=0;i<Math.min(20,Math.ceil(s.straw.n/70));i++){let x=s.straw.x+(i%5)*.68-1.4,z=s.straw.z+Math.floor(i/5)*.7-1.1;m.box(x,.24,z,.62,.48,.59,'#cfb972',i*.25);}
 m.box(s.stone.x,.002,s.stone.z,5,.04,4,'#a3a08b');for(let i=0;i<Math.min(16,Math.ceil(s.stone.n/18));i++){let x=s.stone.x+(i%4)*.9-1.5,z=s.stone.z+Math.floor(i/4)*.8-1.5;m.box(x,.22,z,.78,.44,.7,'#8d938b',i*.33);}
 // Working benches with timber frame shelters.
 const shelter=(x,z,col)=>{m.box(x,.05,z,4.8,.1,3.8,'#9c927b');for(let dx of [-2,2])for(let dz of [-1.6,1.6])m.box(x+dx,1.25,z+dz,.19,2.5,.19,'#795636');m.roof(x,2.5,z,4.85,3.85,.8,col);m.box(x,.8,z,.85,.15,2.7,'#7d5837');m.box(x,.35,z,.7,.7,2.2,'#97754b');};
 shelter(-11,3,'#9e7853');shelter(-11,10,'#ad8356');m.box(-11.8,.46,3.3,.7,.3,.7,'#a25d42');m.box(-10.9,.99,9.8,.87,.1,.45,'#bd9966');
 // Village stockyard and stacked inventory. 
 m.box(-3,.035,1,4.8,.06,3.4,'#9e916c');for(let z of [-.65,2.65])m.box(-3,.11,z,4.7,.10,.15,'#79654b');
 for(let i=0;i<LuteSim.materials.length;i++){let k=LuteSim.materials[i],n=this.sim.stock[k],x=-4.6+i*.8;for(let l=0;l<Math.min(6,Math.ceil(n/10));l++)m.box(x,.11+l*.22,.65,.65,.21,1.35,colors[k]);}
 for(let j of this.sim.jobs){
  m.box(j.x,.024,j.z,4.9,.035,4.1,'#94876c');for(let dx of [-2.48,2.48])for(let dz of [-2.08,2.08])m.box(j.x+dx,.23,j.z+dz,.10,.46,.1,'#d2ac60');
  for(let i=0;i<j.done;i++){let p=j.pieces[i],color=mul(rgb(colors[p.m]),.92+((i*7%13)/13)*.16);m.box(j.x+p.x,p.y,j.z+p.z,p.w,p.h,p.d,color);}
  if(j.status==='Complete'){m.roof(j.x,2.18,j.z,4.8,4.05,.98,j.kind==='Sawmill'?'#94764b':'#855b43');m.box(j.x+1.35,2.85,j.z-.85,.40,1,.40,'#8f8f80');m.box(j.x+1.35,3.38,j.z-.85,.55,.11,.55,'#a5a294');m.box(j.x, .68,j.z+1.86,.83,1.3,.10,'#66492f');}
  for(let i=0;i<3;i++){let k=['stone','brick','plank'][i],n=j.site[k];for(let l=0;l<Math.min(4,Math.ceil(n/12));l++)m.box(j.x-1.3+i*1.25,.09+.18*l,j.z+2.42,.8,.17,.55,colors[k]);}
 }
 // Peripheral grass clumps and stones.
 for(let i=0;i<230;i++){let x=(rng()-.5)*53,z=(rng()-.5)*52;if(Math.abs(x)<2.3||Math.abs(z)<2.1||this.sim.jobs.some(j=>Math.abs(x-j.x)<3&&Math.abs(z-j.z)<3))continue;if(x>24)continue;m.box(x,.07,z,.08,.14,.12,'#627e43',rng()*3);}
 return m;
 }
 people(){let m=new Mesh();for(let a of this.sim.agents){let x=a.x,z=a.z,t=this.sim.time,angle=a.angle,swing=a.walking?Math.sin(t*13+a.id)*.15:0;
  m.box(x,.028,z,.65,.04,.47,'#697c49');if(this.selected===a.id)m.box(x,.047,z,.82,.035,.68,'#dbce7b');let si=Math.sin(angle),co=Math.cos(angle);const local=(u,v)=>[x+u*co+v*si,z-u*si+v*co];let leg=(u,v)=>{let [lx,lz]=local(u,v);m.box(lx,.28,lz,.15,.52,.18,'#4c4538',angle);m.box(lx,.06,lz,.18,.12,.25,'#41382d',angle);};leg(-.12,swing);leg(.12,-swing);
  m.box(x,.82,z,.43,.60,.28,a.color,angle);m.box(x,.62,z,.46,.09,.30,'#553d2a',angle);m.box(x,1.26,z,.29,.30,.27,'#d3a681',angle);m.box(x,1.43,z,.31,.10,.29,'#654b37',angle);
  for(let side of [-1,1]){let [ax,az]=local(side*.27,side*-swing);m.box(ax,.84,az,.13,.43,.15,a.color,angle);m.box(ax,.60,az,.14,.13,.15,'#d3a681',angle);}
  if(a.carry){let [cx,cz]=local(0,.26);m.box(cx,.90,cz,.40,.28,.32,colors[a.carry.m],angle);}
 }
 return m;
 }
 upload(buffer,data){let gl=this.gl;gl.bindBuffer(gl.ARRAY_BUFFER,buffer);gl.bufferData(gl.ARRAY_BUFFER,data,gl.DYNAMIC_DRAW);return data.length/6;}
 drawBuffer(buffer,count){let gl=this.gl;gl.bindBuffer(gl.ARRAY_BUFFER,buffer);gl.enableVertexAttribArray(this.pos);gl.vertexAttribPointer(this.pos,3,gl.FLOAT,false,24,0);gl.enableVertexAttribArray(this.col);gl.vertexAttribPointer(this.col,3,gl.FLOAT,false,24,12);gl.drawArrays(gl.TRIANGLES,0,count);}
 render(dt){this.updatePlayer(dt);const gl=this.gl,c=this.camera(),s=this.sim;let stamp=[s.placed,s.jobs.length,...Object.values(s.stock),...Object.values(s.sources).map(v=>v.n),...s.jobs.map(j=>Object.values(j.site).join(','))].join('|');
 if(stamp!==this.stamp){this.nStatic=this.upload(this.staticBuffer,this.world().data());this.stamp=stamp;}
 gl.clearColor(.72,.78,.72,1);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);for(let k of ['eye','right','up','forward'])gl.uniform3fv(this.u[k],c[k]);gl.uniform2fv(this.u.scale,c.scale);this.drawBuffer(this.staticBuffer,this.nStatic);this.drawBuffer(this.dynamicBuffer,this.upload(this.dynamicBuffer,this.people().data()));
 this.projected=[];let out='';for(let a of s.agents){let p=this.project([a.x,1.65,a.z],c);if(!p)continue;this.projected.push({id:a.id,x:p.x,y:p.y+12});if(this.showLabels&&(this.cameraMode==='orbit'||p.z<18))out+='<span class="label '+(this.selected===a.id?'selected':'')+'" style="left:'+p.x+'px;top:'+p.y+'px">'+a.name+'</span>';}
 if(this.showLabels&&this.cameraMode==='orbit'){const places=[[-16,.9,14,'Straw field'],[-15,3.9,-12,'Timber'],[17,.6,-11,'Clay deposit'],[17,.7,14,'Quarry'],[-11,3.6,3,'Masonry'],[-11,3.6,10,'Sawmill'],[-3,1.9,1,'Stockyard'],...s.jobs.map(j=>[j.x,j.status==='Complete'?3.7:2.5,j.z,j.kind+' '+j.id])];for(let [x,y,z,name]of places){let p=this.project([x,y,z],c);if(p)out+='<span class="label place" style="left:'+p.x+'px;top:'+p.y+'px">'+name+'</span>';}}
 this.labels.innerHTML=out;
 }
}
window.VillageView=VillageView;window.materialColors=colors;
})();
