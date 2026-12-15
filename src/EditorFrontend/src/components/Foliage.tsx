import { useEffect, useState } from 'react'
import { engineBridge } from '../bridge/engineBridge'
import { Leaf, Paintbrush, Eraser } from 'lucide-react'

const request=(op:string,data={})=>engineBridge.sendRequest<any>('flora',{op,...data})
export function useFoliage(){
 const [g,set]=useState<any>(null),[erase,mode]=useState(false),[info,status]=useState<any>({}),[error,fail]=useState('')
 const [index,select]=useState(0)
 const open=()=>request('open').then(r=>{set(r.config);mode(r.erase);status(r)}).catch(e=>fail(String(e)))
 useEffect(()=>{if(location.search.includes('flora=1'))void open()
 return ()=>{void request('close').catch(()=>{})}},[])
 const active=!!g
 useEffect(()=>{
   if(!active)return
   const timer=setInterval(()=>request('status').then(r=>{
     status(r)
     if(!r.active)set(null)
     else set((old:any)=>old&&old.radius!==r.radius?{...old,radius:r.radius}:old)
   }).catch(()=>{}),500)
   return ()=>clearInterval(timer)
 },[active])
 function action(op:string,data={}){
   fail('')
   void request(op,data).then(status).catch(e=>fail(String(e)))
 }
 function change(patch:any,remove=erase){
   const config={...g,...patch}
   set(config);mode(remove);action('config',{config,erase:remove})
 }
 function species(i:number,patch:any){change({palette:g.palette.map((s:any,j:number)=>j===i?{...s,...patch}:s)})}
 function field(key:string,label:string,min:number,max:number,step:number,local=false){
   const value=(local?g.palette[index]:g)[key]
   return <label className="block my-2">{label}<span className="float-right text-emerald-300 tabular-nums">{value}</span>
    <input className="block w-full accent-blue-500" type="range" {...{value,min,max,step}} onChange={e=>local?species(index,{[key]:+e.target.value}):change({[key]:+e.target.value})}/></label>
 }
 function check(key:string,label:string,local=false){
   return <label className="block my-1"><input type="checkbox" checked={(local?g.palette[index]:g)[key]} onChange={e=>local?species(index,{[key]:e.target.checked}):change({[key]:e.target.checked})}/> {label}</label>
 }
 const btn='inline-flex items-center justify-center gap-1 border rounded px-2 py-1.5 hover:bg-white/10 '
 const green='text-emerald-300 border-emerald-400 bg-emerald-400/10'
 const plain='border-white/15 bg-[#202630]'
 const button=<button className={btn+(active?green:plain)} onClick={()=>{if(active){action('close');set(null)}else void open()}}><Leaf size={15}/>Folhagem</button>
 const hud=g&&<div className="absolute bottom-10 left-3 rounded bg-[#11171fee] text-xs text-emerald-200 px-3 py-2 pointer-events-none">Folhagem · {g.radius} m · {g.density}/100 m² · Ctrl apaga · Shift + roda ajusta · Esc sai</div>
 const panel=g&&<section className="p-3 text-xs text-gray-200 bg-[#13171d] rounded border border-white/10">
 <h3 className="font-semibold mb-3 flex gap-2"><Leaf size={16} className="text-emerald-400"/> FERRAMENTA DE FOLHAGEM</h3>
 <div className="grid grid-cols-2 gap-2"><button className={btn+(!erase?green:plain)} onClick={()=>change({},false)}><Paintbrush size={14}/> Pintar</button>
 <button className={btn+(erase?green:plain)} onClick={()=>change({},true)}><Eraser size={14}/> Apagar</button></div>
 {field('radius','Raio do pincel (m)',.5,80,.5)}
 {field('density','Densidade / 100 m²',.1,100,.1)}
 <div className="grid grid-cols-2 gap-3">{field('min','Escala mín.',.1,3,.05)}{field('max','Máx.',.1,3,.05)}</div>
 {check('rotate','Rotação aleatória (0° – 360°)')}
 {check('align','Alinhar às normais')}
 {field('slope','Inclinação máxima (°)',0,90,1)}
 {field('gap','Distância mínima (m)',0,12,.1)}
 {erase&&<>{field('strength','Intensidade',0,1,.01)}{check('selectedOnly','Apagar apenas selecionadas')}</>}
 <h4 className="border-t border-white/10 mt-3 py-3 font-semibold">PALETA · {info.count} instâncias</h4>
 <button className={btn+plain+" mb-2"} onClick={()=>request("import").then(r=>{set(r.config);fail("")}).catch(e=>fail(String(e)))}>+ Adicionar perfis do projeto</button>
 <button className={btn+plain+" mb-2"} onClick={()=>change({palette:g.palette.map((s:any)=>({...s,selected:!g.palette.every((a:any)=>a.selected)}))})}>{g.palette.every((s:any)=>s.selected)?"Desmarcar todas":"Marcar todas"}</button><div className="grid grid-cols-2 gap-1.5">{g.palette.map((s:any,i:number)=><div key={i} className={'relative rounded border '+(index===i?"ring-2 ring-emerald-300 ":"")+(s.selected?'border-blue-400 bg-blue-400/10':'border-white/15')}>
 <input aria-label={s.name} className="absolute left-1 top-1" type="checkbox" checked={s.selected} onChange={e=>{select(i);species(i,{selected:e.target.checked})}}/>
 <button className="w-full pb-1 text-[11px] leading-tight" onClick={()=>select(i)}><img src={'/MegaPlants/'+s.model+'.png'} className="w-full aspect-square object-cover rounded"/>{s.name}</button></div>)}</div>
 <details className="py-3"><summary className="cursor-pointer text-emerald-300">Avançado · {g.palette[index].name}</summary>
 {field('density','Densidade relativa',0,5,.05,true)}{field('weight','Peso',0,5,.01,true)}
 {field('min','Escala mínima',.1,3,.05,true)}{field('max','Escala máxima',.1,3,.05,true)}
 {field('slope','Inclinação (°)',0,90,1,true)}{field('low','Altitude mín. (m)',-500,8000,1,true)}{field('high','Altitude máx. (m)',-500,8000,1,true)}
 {field('gap','Espaçamento (m)',0,20,.1,true)}{field('distance','Visibilidade (m)',5,3000,5,true)}{field('wind','Vento',0,3,.1,true)}{check('shadows','Sombras',true)}
 </details>
 <label>Seed <input type="number" className="bg-black/30 w-20 p-1" value={g.seed} onChange={e=>change({seed:Number(e.target.value)|0})}/></label>
 <select className="bg-[#202630] p-1" value={g.mask} onChange={e=>change({mask:e.target.value})}><option value="all">Toda superfície</option><option value="grass">Grama</option><option value="soil">Terra</option><option value="rock">Rocha</option></select>
 <div className="flex gap-2 mt-3"><button className={btn+plain} onClick={()=>{if(confirm('Limpar a folhagem do terreno?'))action('clear')}}>Limpar</button>
 <button className={btn+green} onClick={()=>{if(confirm('Substituir a distribuição em todo o terreno?'))action('spread')}}>Espalhar no terreno</button></div>
 {!info.terrain&&<p>Crie ou selecione um terreno.</p>}<p className="text-red-300">{error}</p>
 </section>
 return {button,hud,panel,active,close:()=>{if(active){action('close');set(null)}}}
}
