#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class MapSignVerification
{
    const string Root = "Assets/ProjectVector/";
    static readonly string Output = Path.Combine(Path.GetTempPath(),"VectorShowcaseChecks");
    public static void Rebuild()
    {
        MapSignAuthoring.Run();
        Run();
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException();
        Directory.CreateDirectory(Output);
        EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        foreach(var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if(!root.GetComponent<Light>()) root.SetActive(false);
        var camera = new GameObject("Sign check").AddComponent<Camera>();
        camera.enabled=false;
        camera.cullingMask &= ~(1 << LayerMask.NameToLayer("UI"));
        camera.farClipPlane=450;
        camera.fieldOfView=65;
        var rt=RenderTexture.GetTemporary(1920,1080,24);
        var pic=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        var active=RenderTexture.active;
        camera.targetTexture=rt;
        foreach(string key in new[]{"City","Desert","Construction","TestMap"})
        {
            var map=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Shared/Maps/Prefabs/"+key+".prefab"),Vector3.zero,Quaternion.identity);
            var info=map.GetComponent<MapInfo>();
            info.SetBarriersActive(false);
            info.ApplyMatchSky();
            Physics.SyncTransforms();
            void Shot(string title,Vector3 at, Vector3 dir, float size=0)
            {
                camera.transform.SetPositionAndRotation(at,Quaternion.LookRotation(dir,size>0?Vector3.forward:Vector3.up));
                camera.orthographic=size>0;
                if(size>0)camera.orthographicSize=size;
                camera.Render();
                RenderTexture.active=rt;
                pic.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                pic.Apply();
                File.WriteAllBytes(Path.Combine(Output,key+"-"+title+".png"),pic.EncodeToPNG());
            }
            string path=key=="TestMap"?"Alpine Facility/Route markers":"Wayfinding/"+key+" Signs";
            var signs=map.transform.Find(path);
            if(!signs || signs.GetComponent<Collider>() || !signs.GetComponent<MeshRenderer>().enabled ||
               !signs.GetComponent<MeshRenderer>().sharedMaterial.shader.isSupported)
                throw new InvalidOperationException("Invalid sign renderer on "+key);
            var vertices=signs.GetComponent<MeshFilter>().sharedMesh.vertices.Select(v=>signs.TransformPoint(v)).ToArray();
            if(key!="TestMap" && map.GetComponentsInChildren<SpriteRenderer>().Any(s=>s.enabled && (s.name=="ASite" || s.name=="BSite")))
                throw new InvalidOperationException("Duplicate site sprite on "+key);
            foreach(string site in new[]{"A","B"})
            {
                var zone=map.GetComponentsInChildren<SpikePlantZone>().Single(o=>o.name.EndsWith(site)).GetComponent<Collider>().bounds;
                var center=zone.center;
                center.y=zone.min.y;
                int count=vertices.Count(v=>Mathf.Abs(v.y-center.y)<.22f &&
                    Mathf.Abs(v.x-center.x)<zone.extents.x && Mathf.Abs(v.z-center.z)<zone.extents.z);
                if(count<40) throw new InvalidOperationException($"Missing floor mark {key} {site} ({count} vertices)");
                Shot(site+"-top",center+Vector3.up*4,Vector3.down,7);
            }
            foreach(var p in new[]{info.attackSpawnPoints[0],info.defendSpawnPoints[0]})
                Shot(p==info.attackSpawnPoints[0]?"attack":"defense",p.position+Vector3.up*1.6f,p.forward);
            if(key=="Construction")
            {
                Shot("gate",new Vector3(0,1.72f,-44),Vector3.forward);
                Shot("yard",new Vector3(-27,1.7f,12),new Vector3(-1,0,19));
            }
            if(key=="Desert")
            {
                Shot("fork",new Vector3(-13,1.12f,24),Vector3.back);
                Shot("bazaar",new Vector3(20,1.55f,-24),new Vector3(9,-1,3));
            }
            if(key!="TestMap")
                MapSignAuthoring.Inspect(key,(at,face,label)=>
                {
                    if(label.Length==1)
                    {
                        Shot("floor"+label,at-face*2.9f+Vector3.up*3.4f,face*2.9f-Vector3.up*3.4f);
                        return;
                    }
                    if(!vertices.Any(v=>(v-at).sqrMagnitude<4f))
                        throw new InvalidOperationException($"Missing board {key} {label}");
                    Shot(label,at+face*4,-face);
                    if(!Physics.Raycast(at+face*.65f,-face,out var h,3f,~0,QueryTriggerInteraction.Ignore) ||
                       Mathf.Abs(h.distance-.65f)>.12f)
                        throw new InvalidOperationException($"Missing support {key} {label} ({h.distance})");
                });
            else
            {
                Shot("floorA",new Vector3(16.8f,4.25f,-35.44f),new Vector3(3.16f,-2.7f,0));
                Shot("floorB",new Vector3(25.17f,1.38f,39.3f),new Vector3(0,-2.85f,-3.5f));
            }
            Debug.Log("WAYFINDING checked "+key);
            Object.DestroyImmediate(map);
        }
        camera.targetTexture=null;
        RenderTexture.active=active;
        RenderTexture.ReleaseTemporary(rt);
        Object.DestroyImmediate(pic);
        Object.DestroyImmediate(camera.gameObject);
        Debug.Log("WAYFINDING COMPLETE");
    }
}
#endif
