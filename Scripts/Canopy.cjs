// Bake spatially stratified leaf triangles from LOD0. Preserve the original woody mesh at each level.
const fs=require('fs'),dir='Assets/MegaPlants/'
function read(k,l){
 let b=fs.readFileSync(dir+k+'-'+l+'.bin'),n=b.readInt32LE()
 return {h:b.readFloatLE(8),v:new Float32Array(b.buffer,b.byteOffset+12,n*8),ix:new Uint32Array(b.buffer,b.byteOffset+12+32*n)}
}
const sub=(a,b)=>a.map((v,i)=>v-b[i]),cross=([x,y,z],[u,v,w])=>[y*w-z*v,z*u-x*w,x*v-y*u],norm=a=>a.map(x=>x/Math.hypot(...a))
let totals=[0,0,0,0]
for(let k=0;k<32;k++){
 const {h,v,ix}=read(k,0),samples=[]
 totals[0]+=ix.length/3
 for(let i=0;i<ix.length;i+=3){
    let a=ix[i]*8;if(v[a+7]<0||ix[i]>ix[i+2])continue
    let [p,q,r]=[0,1,2].map(j=>[0,1,2].map(l=>v[ix[i+j]*8+l]))
    let area=Math.hypot(...cross(sub(q,p),sub(r,p)))*.5
    if(area>1e-10)samples.push([...p.map((x,j)=>(x+q[j]+r[j])/3),area,v[a+6]])
 }
 if(!samples.length)throw Error(k)
 let seed=3748+k,random=()=>((seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296)
 let nodes=[samples]
 for(let level=0;level<=13;level++){
    if([k>=8?9:8,k>=8?11:10,13].includes(level)){
        let lod=level<=9?3:level<=11?2:1
        let wood=read(k,lod===1?1:2),vertices=[],indices=[],remap=new Map()
        for(let i=0;i<wood.ix.length;i+=3){
            if(wood.v[wood.ix[i]*8+7]>0)continue
            for(let j=i;j<i+3;j++){
                let x=wood.ix[j]
                if(!remap.has(x)){remap.set(x,vertices.length/8);vertices.push(...wood.v.subarray(x*8,x*8+8))}
                indices.push(remap.get(x))
            }
        }
        for(let group of nodes){
            const area=group.reduce((s,p)=>s+p[3],0)
            const center=[0,1,2].map(j=>group.reduce((s,p)=>s+p[j]*p[3],0)/area)
            let n=norm([random()-.5,random()*.8+.12,random()-.5])
            let u=norm(cross(n,[0,1,0])),w=cross(n,u)
            let tone=group.reduce((sum,p)=>sum+p[3]*p[4],0)/area;
            let radius=Math.min(h*(lod===1?.035:lod===2?.071:.115),Math.sqrt(area/1.299)*1.13)
            let start=vertices.length/8,angle=random()*6.283
            for(let i=0;i<3;i++){
                let t=angle+i*2.094395
                let p=center.map((x,j)=>x+radius*(Math.cos(t)*u[j]+Math.sin(t)*w[j]))
                vertices.push(...p,...n,Math.max(.55,Math.min(1.24,tone))*(.93+.14*random()),3+i)
            }
            indices.push(start,start+1,start+2,start+2,start+1,start)
        }
        let header=Buffer.alloc(12);header.writeInt32LE(vertices.length/8);header.writeInt32LE(indices.length,4);header.writeFloatLE(h,8)
        fs.writeFileSync(dir+k+'-crown'+lod+'.bin',Buffer.concat([header,Buffer.from(new Float32Array(vertices).buffer),Buffer.from(new Uint32Array(indices).buffer)]))
        totals[lod]+=indices.length/3
    }
    if(level===13)break
    nodes=nodes.flatMap(g=>{
       if(g.length<2)return [g]
       let lo=[Infinity,Infinity,Infinity],hi=[-Infinity,-Infinity,-Infinity],total=0
       for(let p of g){total+=p[3];for(let j=0;j<3;j++){lo[j]=Math.min(lo[j],p[j]);hi[j]=Math.max(hi[j],p[j])}}
       let d=sub(hi,lo),axis=d.indexOf(Math.max(...d))
       g.sort((a,b)=>a[axis]-b[axis])
       let m=0,sum=0;while(sum<total*.5&&m<g.length-1)sum+=g[m++][3]
       return [g.slice(0,m),g.slice(m)]
    })
 }
}
console.log(totals)
