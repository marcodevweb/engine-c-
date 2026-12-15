const fs=require('fs'),root='Projects/SerraDoVale/',s=require('../Backups/SerraFPS/Main.scene.json'),b=fs.readFileSync('Backups/SerraFPS/vale.heightmap')
const {abs,sin,cos,min,max}=Math,smooth=x=>{x=min(1,max(0,x));return x*x*(3-2*x)}
for(let j=0;j<=1024;j++)for(let i=0;i<=1024;i++){
 let x=i*2-1024,z=j*2-1024,d=abs(z+150),idx=32+4*(j*1025+i),old=b.readFloatLE(idx)
 let shore=248+min(1,abs(x)/90)*(14*sin(x*.019)+7*cos(x*.056)+15*sin(x*.008))
 let bay=-48+smooth((d-shore+20)/62)*48
 let y=bay+smooth((abs(x)-16)/90)*smooth((d-shore)/120)*(16+9*sin(x*.022)+4*cos(x*.077+z*.063))
 let t=smooth((d-315)/178)
 if(d<493)b.writeFloatLE(y*(1-t)+old*t,idx)
}
fs.writeFileSync(root+'Heightmaps/vale.heightmap',b)
s.serraRoad=true;for(let a of s.grove.palette)if(a.model>=8)a.distance=850
Object.assign(s.camera,{position:{x:5,y:2.8,z:80},yawDegrees:-90,pitchDegrees:4})
s.environment.sun.azimuthDegrees=54;s.environment.sun.elevationDegrees=41
let seed=389,r=()=>((seed=Math.imul(1664525,seed)+1013904223>>>0)/4294967296)
for(let i=0;i<6600;i++){
 let z=-150+(r()>.5?1:-1)*(298+r()*328),x=(r()>.5?1:-1)*(17+r()**1.7*390)
 if(z>360&&x<0&&x>-84)continue
 if(abs(x)>111&&abs(z+150)>324&&abs(z+150)<500)continue
 s.grove.items.push({kind:[0,4,16,20,24,28][i%6]+(i%4),x,z,angle:r()*6.28,scale:.65+r()*.78,align:false,terrain:'serra-vale'})
}
fs.writeFileSync(root+'Scenes/Main.scene.json',JSON.stringify(s,null,2))
