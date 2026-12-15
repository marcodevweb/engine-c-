const fs=require('fs'),p='Projects/SerraDoVale/',src='Backups/SerraRefino/',read=f=>JSON.parse(fs.readFileSync(src+f)),save=(f,v)=>fs.writeFileSync(p+f,JSON.stringify(v,null,2))
for(let d of ['Scenes','Heightmaps','Assets','Settings','Thumbnails','Autosaves','WeightMaps','Cache','Logs'])fs.mkdirSync(p+d,{recursive:true})
let s=read('Scenes/Main.scene.json'),t=s.entities.find(e=>e.id==='serra-vale')
let path='Heightmaps/vale.heightmap'
Object.assign(t.terrain,{heightmapRelativePath:path,originalHeightmapRelativePath:path,resolution:1025,widthMeters:2048,lengthMeters:2048,minHeightMeters:-200,maxHeightMeters:600,primaryColorHex:'#354816',secondaryColorHex:'#354816',lineIntensity:0})
Object.assign(s.camera,{position:{x:-26,y:2.1,z:680},yawDegrees:-90,pitchDegrees:-4,moveSpeed:22,nearPlane:.12})
Object.assign(s.environment.sun,{elevationDegrees:41,azimuthDegrees:124,intensityLux:85000})
Object.assign(s.environment.volumetricClouds,{enabled:true,coverage:.62,density:.013,erosionStrength:.3})
s.environment.postProcessing.manualEv100=13.5;s.environment.sun.azimuthDegrees=54;
let seed=24889,r=()=>((seed=Math.imul(1664525,seed)+1013904223>>>0)/4294967296)
let {sin,cos,exp,abs,max,min}=Math,cl=x=>min(1,max(0,x)),smooth=x=>cl(x)**2*(3-2*cl(x)),road=z=>z>366?-60*smooth((z-366)/270)+32*smooth((z-520)/170):0
let b=Buffer.alloc(32+1025**2*4);b.write('ENGHM001');b.writeInt32LE(1025,8);[2048,2048,-200,600].forEach((n,i)=>b.writeFloatLE(n,12+i*4))
for(let j=0;j<=1024;j++)for(let i=0;i<=1024;i++){
 let x=i*2-1024,z=j*2-1024,d=abs(x-road(z)),bridge=smooth((z+440)/110)*smooth((135-z)/110)
 let tunnel=max(smooth((430-z)/120)*smooth((z-98)/120),smooth((-375-z)/120)*smooth((z+720)/120))
 let hill=20+11*sin(x*.018+z*.008)+8*cos(z*.023+x*.019)+3*cos(x*.064+z*.06)+1.35*sin(z*.121-x*.083)+max(0,d-145)*(.115+.065*cos(z*.012+x*.005))
 let y=(hill+29*tunnel)*smooth((d-15)/(91-28*tunnel))-bridge*min(85,max(0,115-d*.26))*smooth((d-14)/32)
 y+=smooth((-z-740)/260)*(47+14*sin(x*.021)+8*cos(x*.075))
 b.writeFloatLE(y,32+(j*1025+i)*4)
}
fs.writeFileSync(p+path,b)
s.grove.items=[];for(let a of s.grove.palette)a.distance=a.model<8?125:660
for(let i=0;i<21500;i++){
 let z=840-r()*1660,d=14+r()**2*490,x=road(z)+(r()<.5?-d:d)
 if(z<140&&z>-440&&d<100)continue
 let bush=i<7300;if(bush){d=12.35+r()**2*25;x=road(z)+(r()<.5?-d:d);if(z<140&&z>-440)continue}
 if(!bush&&d<17)continue; if(d<31&&((z<365&&z>166)||(z< -455&&z> -634)))continue
 let kind=(bush?(r()<.62?0:4):[16,20,20,28,16][Math.floor(r()*5)])+Math.floor(r()*4)
 s.grove.items.push({kind,x,z,scale:bush?.2+r()*.57:.82+r()*.75,angle:r()*6.283,align:false,terrain:t.id})
}
for(let i=0;i<1600;i++){
 let z=(r()<.5?1:-1)*(405+r()*340),x=road(z)+(r()<.5?-1:1)*(15+r()*36)
 if(z< -455&&z> -634)continue
 s.grove.items.push({kind:24+Math.floor(r()*4),x,z,scale:.55+r()*.91,angle:r()*6.28,align:false,terrain:t.id})
}
for(let [a,end] of [[360,170],[-460,-630]])for(let i=0;i<530;i++){
 let x=r()*61-30.5,z=a-10-r()*(a-end-20)
 s.grove.items.push({kind:(i<350?20:0)+Math.floor(r()*4),x,z,scale:i<350?.65+r()*.72:.62+r()*.54,angle:r()*6.28,align:false,terrain:t.id})
}
console.log(s.grove.items.length);save('Scenes/Main.scene.json',s)
