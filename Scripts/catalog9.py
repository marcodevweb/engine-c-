from pathlib import Path
from PIL import Image
import json,io,numpy as np,zipfile,datetime,shutil
catalog=Path('Catalog/catalog.json')
backup=Path('Backups/Pack9')
backup.mkdir(parents=True,exist_ok=True)
if not (backup/'catalog.json').exists(): shutil.copy2(catalog,backup)
c=json.loads(catalog.read_text('utf-8-sig'))
rows=[
('Grass004','Grama verde densa','grass',1.4,'Gramado baixo de folhas verdes entrelaçadas.'),
('grass_ground','Grama campestre natural','grass',2.51,'Vegetação irregular com solo aparente entre as touceiras.'),
('withered_grass','Grama seca','grass',2,'Fibras quebradiças e palha desbotada pelo sol.'),
('Ground094C','Terra escura úmida','soil',2.4,'Solo arenoso escuro e úmido com sulcos de erosão.'),
('cracked_red_ground','Terra seca avermelhada','soil',2,'Argila vermelha compactada com fissuras de ressecamento.'),
('Ground108','Terra com cascalho','soil',1.5,'Sedimentos de leito de rio com seixos cinzentos e cascalho.'),
('Granite002A','Rocha granítica','rock',1.8,'Granito em placa com inclusões minerais e relevo discreto.'),
('cliff_side','Rocha sedimentar','rock',1.83,'Estratos ocres erodidos de uma escarpa sedimentar.'),
('Rock064','Rocha envelhecida com musgo','rock',3,'Blocos de pedra irregular com musgo entre as fraturas.')]
for key,name,cat,scale,desc in rows:
    slug='pack9_'+key.lower()
    path=Path('Packages')/slug/'package.zip'
    path.parent.mkdir(parents=True,exist_ok=True)
    maps={}
    with zipfile.ZipFile('Cache/Pack9/'+key+'.zip') as src, zipfile.ZipFile(path,'w') as dest:
        for k,s in zip(['BaseColor','NormalDX','Roughness','Height','AmbientOcclusion'],['Color','NormalDX','Roughness','Displacement','AmbientOcclusion']):
            derived=key=='Granite002A' and k=='AmbientOcclusion'
            if derived:
                h=np.asarray(Image.open(io.BytesIO(height)).convert('L'),dtype=np.float32)/255
                a=np.zeros_like(h)
                for axis in (0,1):
                    for sign in (-1,1):
                        horizon=np.zeros_like(h)
                        for r in (1,2,4,8,16,32,64):
                            np.maximum(horizon,(np.roll(h,r*sign,axis)-h)*2/r,out=horizon)
                        a+=horizon/np.sqrt(1+horizon*horizon)
                buf=io.BytesIO()
                Image.fromarray(np.rint(255*(1-a/4)).astype('uint8')).save(buf,'PNG')
                b=buf.getvalue()
            else:
                b=src.read(next(n for n in src.namelist() if n.endswith('_'+s+'.jpg')))
            if k=='Height': height=b
            assert Image.open(io.BytesIO(b)).size==(4096,4096)
            fn=slug+'_'+s+('.png' if derived else '.jpg')
            dest.writestr(fn,b)
            maps[k]=dict(mapType=k,fileName=fn,format=fn[-3:].upper(),colorSpace='sRGB' if k=='BaseColor' else 'Linear',widthPx=4096,heightPx=4096,sizeBytes=len(b),isDerived=derived)
    entry=json.loads(Path('Metadata/ground085.json').read_text('utf-8-sig'))
    previews=[dict(id=str(i),kind='pbr',title=t,relativePath=f'Previews/{slug}/{i}.png') for i,t in enumerate(['Plano · 0,5 m','Colinas · 5 m','Montanhas · 50 m','Colinas · 250 m','Montanhas · 1 km'])]
    entry.update(id='material.'+slug,name=name,category='Materiais PBR / Superfícies / '+dict(grass='Grama',soil='Terra',rock='Rocha')[cat],categoryKey=cat,description=desc,packageSizeBytes=path.stat().st_size,installedSizeBytes=sum(m['sizeBytes'] for m in maps.values()),license='CC0 1.0 Universal',source=('https://polyhaven.com/a/' if '_' in key else 'https://ambientcg.com/view?id=')+key,importedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),packageRelativePath=path.as_posix(),metadataRelativePath=f'Metadata/{slug}.json',thumbnailRelativePath=f'Thumbnails/{slug}.png',previews=previews,maps=maps,formats=sorted(set(m['format'] for m in maps.values())),tags=[key,cat,'PBR','Terrain','4K'],defaultPhysicalValues=dict(PhysicalSizeMeters=str(scale),Metallic='0'))
    Path(entry['metadataRelativePath']).write_text(json.dumps(entry,ensure_ascii=False,indent=2),encoding='utf8')
    c['assets']=[e for e in c['assets'] if e['id']!=entry['id']]+[entry]
    print(slug,path.stat().st_size,flush=True)
catalog.write_text(json.dumps(c,ensure_ascii=False,indent=2),encoding='utf8')
