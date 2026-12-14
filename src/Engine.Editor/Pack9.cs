using System.Numerics;
using Engine.Assets;
using Engine.Graphics;
using Engine.Graphics.D3D12;
using Engine.Mathematics;
using Engine.Terrain;
namespace Engine.Editor;

internal static class Pack9
{
    public static int Run()
    {
        var store = new AssetStoreService(Environment.CurrentDirectory);
        var project = Path.GetFullPath("Cache/Pack9/Test");
        Directory.CreateDirectory(project);
        using var gpu = new D3D12Renderer();
        gpu.InitializeForComposition(1920,1080);
        var log = new List<object>();
        foreach(var entry in store.GetCatalog(project).Where(e=>e.Id.StartsWith("material.pack9_")).ToArray())
        {
            var slug = entry.Id.Split('.')[1];
            var folder = Path.GetFullPath("Screenshots/Pack9/"+slug);
            Directory.CreateDirectory(folder);
            var installed=Directory.EnumerateFiles(project,entry.Name+".material.json",SearchOption.AllDirectories).FirstOrDefault();
            var dir=installed==null ? store.InstallToProjectAsync(entry.Id,project,"4K",_=>{},CancellationToken.None).GetAwaiter().GetResult().InstalledDirectory : Path.GetDirectoryName(installed);
            var tex = PbrMaterialProcessing.ResolveObjectTextureSet(dir!,entry.Id) ?? throw new IOException(slug);
            string Derived(string name)=>Path.Combine(dir!,"Textures","Derived",name+".png");
            gpu.UploadTerrainLayerPbrTextures(tex.BaseColorPath,tex.NormalPath,tex.RoughnessPath,tex.AoPath,tex.HeightPath,null,null,null,null,
                Derived("MesoModulation"),Derived("RegionalModulation"),Derived("MacroModulation"),Derived("MesoNormal"));
            var settings = new RenderSettings {
                ShowGrid=false, ShowEditorOverlays=false, HasPaintedPbrLayer=true, VSync=false,
                Layer1PhysicalSizeMeters=float.Parse(entry.DefaultPhysicalValues["PhysicalSizeMeters"],System.Globalization.CultureInfo.InvariantCulture),
                Layer1MultiLayerStrength=0,Layer1Contrast=1,Layer1AnisotropicLevel=16,Layer1StochasticBlend=1,
                VolumetricClouds=new(){Enabled=false}, VolumetricLighting=new(){Enabled=false},
                TerrainWorldRectXZ=new(-1500,-1500,1500,1500),
                Sun=new(){Enabled=true,ElevationDegrees=48,AzimuthDegrees=135,IntensityLux=95000},
                GlobalIllumination=new(){Mode=GlobalIlluminationMode.SkyIrradiance}
            };
            using var stats=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!,"Textures","Derived","MaterialStatistics.json")));
            Vector3 ReadRgb(string key)
            {
                var rgb=stats.RootElement.GetProperty(key);
                return new(rgb[0].GetSingle(),rgb[1].GetSingle(),rgb[2].GetSingle());
            }
            settings.Layer1MaterialMeanBaseColor=ReadRgb("meanBaseColorLinear");
            settings.Layer1MaterialBaseColorStdDev=ReadRgb("baseColorStdDevLinear");
            gpu.UpdateRenderSettings(settings);
            var mask=new TerrainPaintMask(257);
            mask.AddLayer(new TerrainMaterialLayer{Id=slug,AssetId=entry.Id});
            new TerrainPaintSystem().FillLayer(mask,slug,new TerrainPaintHistory());
            gpu.UploadTerrainWeightMap(mask.BuildGpuRgbaWeightTexture(),512);
            foreach(var kind in new[]{"Flat","Hills","Mountains"})
            {
                var hm=new TerrainHeightmap(257,3000,3000,-500,500);
                var td=new TerrainData(slug+kind,hm,64);
                if(kind!="Flat") new TerrainSculptSystem().GenerateProceduralRelief(td,kind=="Hills"?TerrainProceduralPreset.Hills:TerrainProceduralPreset.Mountains,kind=="Hills"?35:180,0.0015f,404,4,false,true,null);
                gpu.WaitForGpu();
                gpu.ClearMeshes();
                foreach(var m in td.CollectChunkUpdates(Vector3.Zero,forceAll:true)) gpu.UploadOrUpdateMesh(m.Id,m);
                gpu.SetSceneRenderables(td.EnumerateChunks().Select(ch=>new SceneRenderable{EntityId=td.EntityId,MeshId=ch.MeshId,Visible=true,WorldMatrix=Matrix4x4.Identity,Material=new TerrainMaterialParams{IsCheckerboard=false,IsTerrainChunk=true,TerrainChunkX=ch.ChunkX,TerrainChunkZ=ch.ChunkZ}}).ToArray());
                int i=0;
                foreach(float d in new[]{0.5f,5,50,250,1000})
                {
                    var target=new Vector3(0,hm.SampleHeight(0,0),0);
                    var eye=target+new Vector3(0,0.8f,0.6f)*d;
                    gpu.SetCamera(CoordinateSystem.CreateLookAtRH(eye,target,Vector3.UnitY),CoordinateSystem.CreatePerspectiveFieldOfViewRH(1f,16f/9,0.03f,6000),eye);
                    for(int j=0;j<4;j++) gpu.RenderFrame();
                    string path=Path.Combine(folder,$"{kind}-{i}.png");
                    bool ok=false;
                    gpu.RequestNativeCapture(path,1920,1080,(success,_)=>ok=success);
                    gpu.RenderFrame();
                    gpu.WaitForGpu();
                    if(!ok) throw new IOException(path);
                    if(kind==new[]{"Flat","Hills","Mountains","Hills","Mountains"}[i]){
                        var dest=entry.Previews[i].RelativePath;
                        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                        File.Copy(path,dest,true);
                    }
                    if(kind=="Flat" && i==0){
                        using var bmp=new Bitmap(path);
                        using var crop=bmp.Clone(new Rectangle(448,28,1024,1024),bmp.PixelFormat);
                        crop.Save(entry.ThumbnailRelativePath,System.Drawing.Imaging.ImageFormat.Png);
                    }
                    i++;
                }
            }
            var times=Enumerable.Range(0,120).Select(_=>gpu.RenderFrame().RawFrameTimeMs).Average();
            log.Add(new{slug,gpu.GpuName,times,fps=1000/times,material=gpu.GetTerrainMaterialDiagnostics()});
            File.WriteAllText("Screenshots/Pack9/results.json",System.Text.Json.JsonSerializer.Serialize(log));
        }
        return log.Count==9?0:1;
    }
}
