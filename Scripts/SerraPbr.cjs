const fs=require('fs'),z=require('zlib'),crypto=require('crypto'),N=1024,cat=require('../Catalog/catalog.json')
function png(file,fn){
 let u=i=>{let b=Buffer.alloc(4);b.writeUInt32BE(i);return b},chunk=(name,data)=>{let b=Buffer.concat([Buffer.from(name),data]);return Buffer.concat([u(data.length),b,u(z.crc32(b))])}
 let pixels=Buffer.alloc(N*(N*3+1)),i=0
 for(let y=0;y<N;y++){i++;for(let x=0;x<N;x++)for(let v of fn(x,y))pixels[i++]=Math.min(255,Math.max(0,Math.round(v)))}
 fs.writeFileSync(file,Buffer.concat([Buffer.from('89504e470d0a1a0a','hex'),chunk('IHDR',Buffer.concat([u(N),u(N),Buffer.from([8,2,0,0,0])])),chunk('IDAT',z.deflateSync(pixels)),chunk('IEND',Buffer.alloc(0))]))
}
let defs=[['Asfalto serrano','asphalt',95,90,85],['Concreto do vale','concrete',177,174,163],['Aço galvanizado','metal',123,131,136],['Faixa marfim','paint',235,232,211],['Faixa âmbar','paint',245,179,40],['Luminária quente','metal',255,214,143],['Solo do vale','grass',83,99,46]]
for(let [k,[name,categoryKey,...rgb]] of defs.entries()){
 let slug='serra'+k,id='material.'+slug,dir='Cache/'+slug+'/',dest='Packages/'+slug+'/',zip=dest+'package.zip'
 for(let d of [dir,dest])fs.mkdirSync(d,{recursive:true})
 let a={...cat.assets.find(e=>e.id==='material.pack9_grass004'),id,name,categoryKey,category:'Materiais PBR / Serra do Vale',description:name+' · Rodovia Serra do Vale',source:'Engine • Procedural',license:'Original local',widthPx:N,heightPx:N,resolution:'1K',availableResolutions:['1K'],formats:['PNG'],tags:['Serra',categoryKey,'PBR'],maps:{},packageRelativePath:zip,metadataRelativePath:'Metadata/'+slug+'.json',thumbnailRelativePath:'Thumbnails/'+slug+'.png',previews:[],installedSizeBytes:0,importedUtc:new Date().toISOString()}
 let hash=(x,y)=>{let n=Math.imul(x+1731*y+435*k,0x45d9f3b);n=Math.imul(n^(n>>>16),0x45d9f3b);return ((n^(n>>>16))>>>0)/4294967296-.5}
 function noise(x,y,s){let m=N/s,X=x/s,Y=y/s,i=X|0,j=Y|0,t=X-i,r=Y-j;return (1-r)*((1-t)*hash(i,j)+t*hash((i+1)%m,j))+r*((1-t)*hash(i,(j+1)%m)+t*hash((i+1)%m,(j+1)%m))}
 let field=Float32Array.from({length:N*N},(_,i)=>{let x=i%N,y=i>>10;return 40*hash(x,y)+26*noise(x,y,2)+14*noise(x,y,8)+(k===6?85:18)*noise(x,y,64)+14*noise(x,y,256)})
 let h=(x,y)=>field[(x&1023)+(y&1023)*1024]*(k===0||k===6?1:.45),g=v=>[v,v,v]
 for(let [type,fn] of Object.entries({BaseColor:(x,y)=>rgb.map(c=>c+h(x,y)),NormalDX:(x,y)=>[128+h(x-1,y)-h(x+1,y),128+h(x,y-1)-h(x,y+1),252],Roughness:(x,y)=>g((k===2?102:195)-h(x,y)),Height:(x,y)=>g(128+h(x,y)),AmbientOcclusion:(x,y)=>g(244+h(x,y)*.6),...(k===2?{Metallic:()=>g(236)}:{}),...(k===5?{Emissive:()=>rgb}:{})})){
 let fileName=slug+'_'+type+'.png',file=dir+fileName
 if(!process.argv[2])png(file,fn)
 let sizeBytes=fs.statSync(file).size;a.installedSizeBytes+=sizeBytes;a.maps[type]={mapType:type,fileName,format:'PNG',colorSpace:type==='BaseColor'?'sRGB':'Linear',widthPx:N,heightPx:N,sizeBytes,isDerived:false}
 if(type==='BaseColor')fs.copyFileSync(file,a.thumbnailRelativePath)
 }
 if(!process.argv[2])continue
 a.packageSizeBytes=fs.statSync(zip).size;a.defaultPhysicalValues={PhysicalSizeMeters:'4',Metallic:k===2?'1':'0',SHA256:crypto.createHash('sha256').update(fs.readFileSync(zip)).digest('hex')}
 fs.writeFileSync(a.metadataRelativePath,JSON.stringify(a,null,2));cat.assets=cat.assets.filter(e=>e.id!==id);cat.assets.unshift(a)
}
if(process.argv[2])fs.writeFileSync('Catalog/catalog.json',JSON.stringify(cat,null,2))
