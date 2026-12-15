#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Offline only. Rebuilds the source textures in place so existing sprite GUIDs survive.
public static class EquipmentPortraitBaker
{
    const string Root = "Assets/ProjectVector/";
    const string Folder = EquipmentIconsAuthoring.Folder + "/";
    const string Chat = Root + "Shared/Resources/Chat/";

    public static void Bake()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Use a separate batch editor.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Root+"Editor/Authoring/EquipmentPortrait.shader");
        if (!shader || !shader.isSupported) throw new InvalidOperationException("Portrait shader missing");
        var camera = new GameObject("Portrait").AddComponent<Camera>();
        camera.enabled = false;
        camera.orthographic = true;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.allowHDR = false;
        var ink = new Material(shader);
        try
        {
            for (int i=0;i<14;i++)
            {
                var id = i==13 ? "KnifeBody" : EquipmentIconsAuthoring.Names[i]+"_0_Body";
                var path = Directory.GetFiles(Root+"Shared/Weapons/Assets",id+".prefab",SearchOption.AllDirectories).Single();
                Capture(camera, ink, i, Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path.Replace('\\','/'))));
            }
            Capture(camera, ink, 14, Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Modules/Match/Device/Art/VectorSpike.prefab")));
            for (int i=15;i<17;i++)
            {
                var model = new GameObject("Armor plate",typeof(MeshFilter),typeof(MeshRenderer));
                var mesh = Plate(i==16);
                model.GetComponent<MeshFilter>().sharedMesh=mesh;
                try { Capture(camera,ink,i,model); } finally { Object.DestroyImmediate(mesh); }
            }
        }
        finally
        {
            Object.DestroyImmediate(camera.gameObject);
            Object.DestroyImmediate(ink);
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("PORTRAITS baked");
    }

    // The shop has no wearable armor meshes. A beveled shield with one/two raised chevrons
    // reads at the small health HUD size and fits the existing ShieldHud sprite rects.
    static Mesh Plate(bool heavy)
    {
        var vertices = new System.Collections.Generic.List<Vector3>();
        var indices = new System.Collections.Generic.List<int>();
        void Tri(Vector3 a,Vector3 b,Vector3 c)
        {
            int n=vertices.Count;
            vertices.Add(a);vertices.Add(b);vertices.Add(c);
            indices.Add(n);indices.Add(n+1);indices.Add(n+2);
        }
        var outline = new Vector3[]{new(0,1),new(.94f,.69f),new(.79f,-.34f),new(0,-1),new(-.79f,-.34f),new(-.94f,.69f)};
        for(int i=0;i<outline.Length;i++)
        {
            var a=outline[i]; var b=outline[(i+1)%outline.Length];
            var innerA=a*.81f-Vector3.forward*.19f;var innerB=b*.81f-Vector3.forward*.19f;
            Tri(a,b,innerA); Tri(innerA,b,innerB);
            Tri(innerA,innerB,Vector3.back*.06f);
        }
        for(int i=0;i<(heavy?2:1);i++)
        {
            float y=(heavy?.29f:.11f)-.42f*i;
            foreach(int s in new[]{-1,1})
            {
                var a=new Vector3(0,y+.29f,-.33f);var b=new Vector3(s*.51f,y+.08f,-.33f);
                var c=a+new Vector3(0,-.23f,.11f);var d=b+new Vector3(0,-.23f,.11f);
                if(s>0){Tri(a,b,c);Tri(b,d,c);}else{Tri(b,a,c);Tri(d,b,c);}
            }
        }
        var m=new Mesh{vertices=vertices.ToArray(),triangles=indices.ToArray()};
        m.RecalculateNormals();m.RecalculateBounds();return m;
    }

    static void Capture(Camera cam, Material ink, int index, GameObject model)
    {
        const int w=1024,h=445;
        var old=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,4);
        var tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
        try
        {
            model.SetActive(true);
            if (index == 13) model.transform.rotation = Quaternion.Euler(0, 0, 80);
            var parts=model.GetComponentsInChildren<MeshRenderer>().Where(p=>p.enabled).ToArray();
            var bounds=parts.First().bounds;
            foreach(var part in parts)
            {
                bounds.Encapsulate(part.bounds);
                part.sharedMaterials=Enumerable.Repeat(ink,Math.Max(1,part.sharedMaterials.Length)).ToArray();
            }
            var size=bounds.size;
            var direction=size.z<size.x ? Vector3.forward : Vector3.right;
            if(index==14) direction=new Vector3(.48f,-.32f,1).normalized;
            cam.transform.rotation=Quaternion.LookRotation(direction,Vector3.up);
            float extent=0, height=0;
            foreach(var part in parts)
            {
                var local=part.localBounds;
                for(int corner=0;corner<8;corner++)
                {
                    var p=local.center+Vector3.Scale(local.extents,new Vector3((corner&1)==0?-1:1,(corner&2)==0?-1:1,(corner&4)==0?-1:1));
                    var delta=part.transform.TransformPoint(p)-bounds.center;
                    extent=Mathf.Max(extent,Mathf.Abs(Vector3.Dot(delta,cam.transform.right)));
                    height=Mathf.Max(height,Mathf.Abs(Vector3.Dot(delta,cam.transform.up)));
                }
            }
            cam.targetTexture=rt;
            cam.aspect=(float)w/h;
            cam.orthographicSize=Mathf.Max(extent/cam.aspect,height)*(index>=15?1.56f:1.09f);
            float radius=bounds.size.magnitude;
            cam.transform.position=bounds.center-direction*(radius+1);
            cam.nearClipPlane=.01f;
            cam.farClipPlane=radius*2+2;
            cam.Render();RenderTexture.active=rt;
            tex.ReadPixels(new Rect(0,0,w,h),0,0);tex.Apply();
            var pixels=tex.GetPixels32();
            int count=0;
            for(int k=0;k<pixels.Length;k++)
            {
                if(pixels[k].b<10){pixels[k]=default;continue;}
                count++;
                pixels[k].a=255;
            }
            if(count<1000)throw new InvalidOperationException("Empty portrait "+model.name);
            tex.SetPixels32(pixels);tex.Apply();
            string key=index<14?"Weapon_"+index:index==14?"Device":index==15?"LightShield":"HeavyShield";
            Debug.Log($"PORTRAIT {key} {model.name} size={size:F3} pixels={count}");
            File.WriteAllBytes(Folder+key+".png",tex.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture=null;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tex);Object.DestroyImmediate(model);
        }
    }

    public static void BakeChatTabs()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Use a separate batch editor.");
        // Only the two channel states. The six authored chat sprites stay untouched.
        foreach (bool selected in new[] { false, true })
        {
            const int w = 440, h = 144;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                var fill = selected ? new Color32(54, 79, 193, 255) : new Color32(16, 25, 65, 255);
                var border = selected ? new Color32(93, 119, 255, 255) : new Color32(44, 60, 117, 255);
                var accent = new Color32(111, 203, 255, 255);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int edge = Math.Min(Math.Min(x, w - 1 - x), Math.Min(y, h - 1 - y));
                    int corner = Math.Min(x + h - 1 - y, w - 1 - x + y) - 24;
                    var color = corner < 0 ? default : edge < 4 || corner < 5 ? border : fill;
                    if (selected && corner >= 0 && y < 10) color = accent;
                    tex.SetPixel(x, y, color);
                }
                var path = Chat + (selected ? "ChatTabSelected.png" : "ChatTabNormal.png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            finally { Object.DestroyImmediate(tex); }
        }
    }
}
#endif
