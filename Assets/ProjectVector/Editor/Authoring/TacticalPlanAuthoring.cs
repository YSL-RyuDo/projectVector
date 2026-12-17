#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Offline only. Project the walkable surface, including passages underneath roofs.
// The raster uses the exact square used by MiniMapCamera before team rotation.
public static class TacticalPlanAuthoring
{
    const string Root="Assets/ProjectVector/Shared/Maps/";
    const int Size=1024;
    static readonly string[] Maps={"City","Construction","TestMap","Desert"};

    public static void Bake() => BakeMaps(Maps);
    public static void BakeTrain() => BakeMaps(new[]{"Train"});

    static void BakeMaps(string[] keys)
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Offline map bake only");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        if(!AssetDatabase.IsValidFolder(Root+"Art/Plans"))
            AssetDatabase.CreateFolder(Root+"Art","Plans");
        foreach(var key in keys)
        {
            var map=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Prefabs/"+key+".prefab"),Vector3.zero,Quaternion.identity);
            try
            {
                var info=map.GetComponent<MapInfo>();
                info.SetBarriersActive(false);
                Physics.SyncTransforms();
                var refs=new SerializedObject(map.GetComponentInChildren<MiniMapWorldReferences>(true));
                var center=((Transform)refs.FindProperty("fullMapCenter").objectReferenceValue).position;
                float radius=refs.FindProperty("fullMapSize").floatValue;
                var rail=map.GetComponentInChildren<TrainPath>();
                if(rail)
                {
                    rail.BuildPath();
                    var bounds=new Bounds(rail.Points[0].position,Vector3.zero);
                    foreach(var node in rail.Points)bounds.Encapsulate(node.position);
                    center=bounds.center;
                    radius=Mathf.Ceil(Mathf.Max(bounds.extents.x,bounds.extents.z)+45);
                    var train=map.GetComponentInChildren<PayloadTrainController>();
                    train.LocomotiveA.gameObject.SetActive(false);
                    train.LocomotiveB.gameObject.SetActive(false);
                    var cars=new SerializedObject(train).FindProperty("cargoCars");
                    for(int i=0;i<cars.arraySize;i++)
                        ((Transform)cars.GetArrayElementAtIndex(i).objectReferenceValue).gameObject.SetActive(false);
                }
                var surface=Walkable(map,center,radius);
                var heights=new float[Size*Size];
                Array.Fill(heights,float.NegativeInfinity);
                float scale=Size/(2*radius);
                Vector3 Pixel(Vector3 v) => new Vector3((v.x-center.x)*scale+Size*.5f,v.y,(v.z-center.z)*scale+Size*.5f);
                var verts=surface.vertices.Select(Pixel).ToArray();
                var idx=surface.indices;
                for(int j=0;j<idx.Length;j+=3)
                    Rasterize(heights,verts[idx[j]],verts[idx[j+1]],verts[idx[j+2]]);
                var seeds=info.attackSpawnPoints.Concat(info.defendSpawnPoints).Concat(info.deathmatchSpawnPoints ?? Array.Empty<Transform>())
                    .Where(t=>t).Select(t=>Pixel(t.position)).ToArray();
                if(rail)
                {
                    var extras=map.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("Spawn ")&&t.name.Contains("(")).Select(t=>Pixel(t.position));
                    seeds=seeds.Concat(extras.Where(p=>Math.Abs(heights[(int)p.z*Size+(int)p.x]-p.y)<1.5f)).ToArray();
                }
                var reachable=Reachable(heights,seeds);
                int area=reachable.Count(v=>v);
                if(area<Size*Size/(rail?60:10) || area>Size*Size*(rail ? .96f:.65f))
                    throw new InvalidOperationException(key+" invalid floor area "+area);
                Debug.Log($"PLAN {key} center={center} tris={idx.Length/3} reachable={area}");
                var zones=map.GetComponentsInChildren<SpikePlantZone>().OrderBy(z=>z.name).Select(z=>z.GetComponent<Collider>().bounds).ToArray();
                if(!rail && zones.Length!=2) throw new Exception(key+" site count");
                var texture=new Texture2D(Size,Size,TextureFormat.RGB24,false);
                if(rail)
                {
                    // Limit the projection to the playable corridor, excluding the
                    // surrounding buildings and the distant ground plane.
                    var mask=new bool[reachable.Length];
                    void Include(Vector3 world,float metres)
                    {
                        var p=Pixel(world);
                        int r=Mathf.CeilToInt(metres*scale);
                        for(int z=Math.Max(0,(int)p.z-r);z<Math.Min(Size,(int)p.z+r);z++)
                        for(int x=Math.Max(0,(int)p.x-r);x<Math.Min(Size,(int)p.x+r);x++)
                            if((x-p.x)*(x-p.x)+(z-p.z)*(z-p.z)<r*r)mask[z*Size+x]=true;
                    }
                    for(float d=0;d<=rail.TotalLength;d+=2)Include(rail.GetPosition(d),22);
                    foreach(var t in map.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("Spawn ")&&t.name.Contains("(")))
                    {
                        Include(t.position,16);
                        var near=rail.Points.OrderBy(n=>(n.position-t.position).sqrMagnitude).First();
                        for(float f=0;f<=1;f+=.1f)Include(Vector3.Lerp(t.position,near.position,f),12);
                    }
                    for(int i=0;i<mask.Length;i++)reachable[i]&=mask[i];
                }
                var pixels=Paint(heights,reachable,center,scale,zones);
                if(rail)
                {
                    for(float d=0;d<rail.TotalLength;d+=.12f)
                    {
                        var p=Pixel(rail.GetPosition(d));
                        for(int x=-3;x<=3;x++)
                        for(int z=-3;z<=3;z++)
                        {
                            int i=((int)p.z+z)*Size+(int)p.x+x;
                            if(pixels[i].r==252)continue;
                            pixels[i]=x*x+z*z<8 ? new Color32(252,194,75,255) : new Color32(61,54,37,255);
                        }
                    }
                }
                texture.SetPixels32(pixels);
                texture.Apply();
                string path=Root+"Art/Plans/"+key+".png";
                File.WriteAllBytes(path,texture.EncodeToPNG());
                Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType=TextureImporterType.Default;
                importer.textureCompression=TextureImporterCompression.Uncompressed;
                importer.wrapMode=TextureWrapMode.Clamp;
                importer.filterMode=FilterMode.Bilinear;
                importer.mipmapEnabled=true;
                importer.SaveAndReimport();
                if(rail)
                {
                    string prefabPath=Root+"Prefabs/"+key+".prefab";
                    using var edit=new PrefabUtility.EditPrefabContentsScope(prefabPath);
                    var author=new SerializedObject(edit.prefabContentsRoot.GetComponent<MiniMapWorldReferences>());
                    ((Transform)author.FindProperty("fullMapCenter").objectReferenceValue).position=center;
                    author.FindProperty("fullMapSize").floatValue=radius;
                    author.FindProperty("tacticalPlan").objectReferenceValue=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    author.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            finally { Object.DestroyImmediate(map); }
        }
    }

    static NavMeshTriangulation Walkable(GameObject map, Vector3 center,float radius)
    {
        var sources=new List<NavMeshBuildSource>();
        NavMeshBuilder.CollectSources(map.transform,~0,NavMeshCollectGeometry.PhysicsColliders,0,
            new List<NavMeshBuildMarkup>(),sources);
        var cfg=NavMesh.GetSettingsByIndex(0);
        cfg.agentRadius=.34f;
        cfg.agentHeight=1.65f;
        cfg.agentClimb=.38f;
        cfg.agentSlope=48;
        cfg.overrideVoxelSize=true;
        cfg.voxelSize=.07f;
        cfg.minRegionArea=1;
        cfg.overrideTileSize=true;
        cfg.tileSize=256;
        center.y=0;
        var data=NavMeshBuilder.BuildNavMeshData(cfg,sources,new Bounds(center,new Vector3(radius*2,12,radius*2)),Vector3.zero,Quaternion.identity);
        if(!data) throw new Exception("No navigation data for "+map.name);
        var instance=NavMesh.AddNavMeshData(data);
        try { return NavMesh.CalculateTriangulation(); }
        finally { instance.Remove(); Object.DestroyImmediate(data); }
    }

    static void Rasterize(float[] heights,Vector3 a,Vector3 b,Vector3 c)
    {
        int x0=Math.Max(0,Mathf.FloorToInt(Math.Min(a.x,Math.Min(b.x,c.x))));
        int x1=Math.Min(Size-1,Mathf.CeilToInt(Math.Max(a.x,Math.Max(b.x,c.x))));
        int z0=Math.Max(0,Mathf.FloorToInt(Math.Min(a.z,Math.Min(b.z,c.z))));
        int z1=Math.Min(Size-1,Mathf.CeilToInt(Math.Max(a.z,Math.Max(b.z,c.z))));
        var u=b-a;
        var v=c-a;
        float det=u.x*v.z-u.z*v.x;
        if(Math.Abs(det)<1e-6f)return;
        for(int z=z0;z<=z1;z++)
        for(int x=x0;x<=x1;x++)
        {
            float dx=x+.5f-a.x, dz=z+.5f-a.z;
            float s=(dx*v.z-dz*v.x)/det, t=(dz*u.x-dx*u.z)/det;
            if(s<-.0001f || t<-.0001f || s+t>1.0001f)continue;
            int i=z*Size+x;
            float h=a.y+s*u.y+t*v.y;
            if(float.IsNegativeInfinity(heights[i]) || h<heights[i]) heights[i]=h;
        }
    }

    static bool[] Reachable(float[] heights,Vector3[] seeds)
    {
        var seen=new bool[heights.Length];
        var queue=new Queue<int>();
        foreach(var p in seeds)
        {
            int i=(int)p.z*Size+(int)p.x;
            if(i<0 || i>=heights.Length || Math.Abs(heights[i]-p.y)>1.5f)
            {
                throw new InvalidOperationException("Missing spawn on tactical plan "+p);
            }
            seen[i]=true;
            queue.Enqueue(i);
        }
        while(queue.Count>0)
        {
            int i=queue.Dequeue();
            void Visit(int n)
            {
                if(seen[n] || Math.Abs(heights[n]-heights[i])>.48f) return;
                seen[n]=true;
                queue.Enqueue(n);
            }
            if(i%Size>0)Visit(i-1);
            if(i%Size<Size-1)Visit(i+1);
            if(i>=Size)Visit(i-Size);
            if(i<seen.Length-Size)Visit(i+Size);
        }
        return seen;
    }

    static Color32[] Paint(float[] heights,bool[] open,Vector3 center,float scale,Bounds[] zones)
    {
        var pixels=new Color32[open.Length];
        var wall=new Color32(22,32,44,255);
        var edge=new Color32(181,206,216,255);
        var blue=new Color32(37,190,229,255);
        var coral=new Color32(255,111,80,255);
        for(int i=0;i<pixels.Length;i++)
        {
            int x=i%Size, y=i/Size;
            bool grid=x%64==0 || y%64==0;
            if(!open[i])
            {
                pixels[i]=grid?new Color32(30,43,56,255):wall;
                continue;
            }
            float lift=Mathf.Clamp(heights[i]*9,-18,22)+(grid?4:0);
            Color32 paint=new Color32((byte)(80+lift),(byte)(101+lift),(byte)(119+lift),255);
            for(int k=0;k<zones.Length;k++)
            {
                var zone=zones[k];
                float u=zone.extents.x-Math.Abs(center.x+(x+.5f-Size/2)/scale-zone.center.x);
                float v=zone.extents.z-Math.Abs(center.z+(y+.5f-Size/2)/scale-zone.center.z);
                if(u<0||v<0)continue;
                var accent=k==0?blue:coral;
                paint=Math.Min(u,v)*scale<3?accent:Color32.Lerp(paint,accent,(x+y)%14<3?.56f:.38f);
            }
            for(int d=1;d<=2;d++)
                if(x<d || x>=Size-d || y<d || y>=Size-d ||
                   !open[i-d] || !open[i+d] || !open[i-d*Size] || !open[i+d*Size]) paint=edge;
            pixels[i]=paint;
        }
        return pixels;
    }
}
#endif
