using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static class SentinelShopArt
{
    static Bounds Body(Transform model)
    {
        var mesh = new Mesh();
        var bounds = new Bounds();
        bool first = true;
        foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!skin.enabled || !skin.sharedMesh) continue;
            skin.BakeMesh(mesh);
            foreach (var vertex in mesh.vertices)
            {
                var p = skin.transform.position + skin.transform.rotation*vertex;
                if (first) { first=false; bounds = new Bounds(p,Vector3.zero); }
                else bounds.Encapsulate(p);
            }
        }
        Object.DestroyImmediate(mesh);
        return bounds;
    }

    public static void Inspect()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException();
        var lobby = Object.Instantiate(Resources.Load<GameObject>("LobbyCharacter/Casual1"));
        Debug.Log($"AXIS lobby {Body(lobby.transform).min.y:F4}");
        Object.DestroyImmediate(lobby);
        var g = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectVector/Shared/Characters/Prefabs/Sentinel/Sentinel.prefab"));
        var model = g.transform.Find("Model");
        model.gameObject.SetActive(true);
        var a = model.GetComponentInChildren<Animator>(true);
        a.enabled = true;
        a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        a.Rebind();
        a.Update(0);
        var cc = g.GetComponent<CharacterController>();
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position = new Vector3(0,-.5f,0);
        floor.transform.localScale = new Vector3(10,1,10);
        g.transform.position = Vector3.up;
        Physics.SyncTransforms();
        for (int i=0; i<30; i++) cc.Move(Vector3.down*.08f);
        Physics.SyncTransforms();
        if (!cc.isGrounded) throw new Exception("Ground check failed");
        var solver = g.GetComponent<SentinelFootContact>();
        void Run(string method) => typeof(SentinelFootContact).GetMethod(method,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(solver,null);
        Run("Awake");
        var colliders = g.GetComponentsInChildren<Collider>(true);
        foreach (var clip in a.runtimeAnimatorController.animationClips.Distinct()
            .Where(c=>c.name.Contains("Idle") || c.name.Contains("Aiming")))
        {
            Run("OnDisable");
            clip.SampleAnimation(a.gameObject,clip.length*.4f);
            var positions = colliders.Select(c=>c.transform.position).ToArray();
            var before = Body(model).min.y;
            Run("LateUpdate");
            float after = Body(model).min.y;
            Debug.Log($"AXIS {clip.name} {before:F4} -> {after:F4}");
            if (!positions.SequenceEqual(colliders.Select(c=>c.transform.position)))
                throw new Exception("Colliders moved");
            if (Mathf.Abs(after) > .025f) throw new Exception(clip.name);
        }
        Object.DestroyImmediate(g);
        Object.DestroyImmediate(floor);
        var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(
            "Assets/ProjectVector/Modules/Lobby/Scenes/Lobby.unity", UnityEditor.SceneManagement.OpenSceneMode.Additive);
        var panel = scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<VectorShopPanel>(true)).First();
        for (int style=1; style<=4; style++)
        {
            var item = new VectorShopItem { id=100+(style-1)*4, skin=style, kind=0 };
            var sprite = panel.Icon(item);
            if (!sprite || sprite != Resources.Load<Sprite>("Shop/Haeun"+style)) throw new Exception("Portrait "+style);
        }
        UnityEditor.SceneManagement.EditorSceneManager.CloseScene(scene,true);
        Debug.Log("ART PASS");
    }
    const string Folder="Assets/ProjectVector/Modules/Lobby/Resources/Shop/";
    public static void Generate()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException();
        var g=Object.Instantiate(Resources.Load<GameObject>("LobbyCharacter/Casual1"));
        var a=g.GetComponentInChildren<Animator>();
        a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        a.Rebind(); a.Update(0);
        foreach (Transform t in g.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=31;
        var shader=Resources.Load<Shader>("Shop/VectorPreview");
        foreach (var skin in g.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            skin.sharedMaterials=skin.sharedMaterials.Select(src=>{
                var m=new Material(shader);
                m.SetTexture("_BaseMap",src.mainTexture);
                return m;
            }).ToArray();
        }
        var cam=new GameObject("Sentinel portrait").AddComponent<Camera>();
        cam.orthographic=true;
        cam.cullingMask=1<<31;
        cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=Color.clear;
        cam.allowHDR=false;
        cam.orthographicSize=.79f;
        var target=new RenderTexture(768,896,24,RenderTextureFormat.ARGB32);
        cam.targetTexture=target;
        cam.transform.SetPositionAndRotation(new Vector3(0,2.246f,-6),Quaternion.identity);
        g.transform.rotation=Quaternion.Euler(0,161,0);
        var tex=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
        for(int style=1;style<=4;style++)
        {
            if (OutfitPalette.Apply(g,2,style)==0) throw new Exception("No dyed material");
            cam.Render();
            var old=RenderTexture.active;
            RenderTexture.active=target;
            tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
            tex.Apply();
            RenderTexture.active=old;
            string path=Folder+"Haeun"+style+".png";
            File.WriteAllBytes(path,tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Sprite;
            importer.spriteImportMode=SpriteImportMode.Single;
            importer.alphaIsTransparency=true;
            importer.mipmapEnabled=false;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            if(!AssetDatabase.LoadAssetAtPath<Sprite>(path)) throw new Exception(path);
        }
        cam.targetTexture=null;
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(cam.gameObject);
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(g);
        Debug.Log("ART PASS");

    }
}
