import requests, pathlib, zipfile, hashlib, concurrent.futures, io
from PIL import Image
root=pathlib.Path('Cache/Pack9')
root.mkdir(parents=True,exist_ok=True)
def get(url):
    r=requests.get(url,timeout=100)
    r.raise_for_status()
    return r
def fetch(key):
    out=root/(key+'.zip')
    if not out.exists():
        if '_' in key:
            data=get('https://api.polyhaven.com/files/'+key).json()
            with zipfile.ZipFile(out.with_suffix('.tmp'),'w') as z:
                for k,n in zip(['Diffuse','nor_dx','Rough','AO','Displacement'],['Color','NormalDX','Roughness','AmbientOcclusion','Displacement']):
                    f=data[k]['4k']['jpg']
                    b=get(f['url']).content
                    assert hashlib.md5(b).hexdigest()==f['md5']
                    assert Image.open(io.BytesIO(b)).size==(4096,4096)
                    z.writestr(key+'_4K-JPG_'+n+'.jpg',b)
        else:
            file=key+'_4K-JPG.zip'
            local=pathlib.Path('..')/file
            out.with_suffix('.tmp').write_bytes(local.read_bytes() if local.exists() else get('https://ambientcg.com/get?file='+file).content)
        out.with_suffix('.tmp').replace(out)
    with zipfile.ZipFile(out) as z:
        print(key,[n.split('_')[-1] for n in z.namelist() if n.endswith('.jpg')],flush=True)
def run(key):
    try: fetch(key)
    except Exception as e: print(key,repr(e),flush=True)
with concurrent.futures.ThreadPoolExecutor(3) as pool:
    list(pool.map(run,'Grass004 grass_ground withered_grass Ground094C cracked_red_ground Ground108 Granite002A cliff_side Rock064'.split()))
