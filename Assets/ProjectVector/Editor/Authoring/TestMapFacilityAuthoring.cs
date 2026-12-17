#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Rebuild the TestMap-only artwork in edit mode. No runtime geometry or colliders.
public sealed class TestMapFacilityAuthoring : MapSignGeometry
{
    const string Map = "Assets/ProjectVector/Shared/Maps/Prefabs/TestMap.prefab";
    const string Group = "Alpine Facility";
    static void CheckMount(MeshCollider[] surfaces,Vector3 center,Vector3 x, Vector3 y, string name)
    {
        Vector3 intoWall=Vector3.Cross(x,y).normalized;
        foreach(int i in new[]{-1,1})
        foreach(int j in new[]{-1,1})
        {
            var point=center+x*i+y*j;
            var ray=new Ray(point-intoWall*.2f,intoWall);
            if(!surfaces.Any(c=>c.Raycast(ray,out var hit,.25f) && Mathf.Abs(hit.distance-.2f)<.04f))
                Debug.LogWarning($"RANGE unsupported {name} at {point}");
        }
    }

    void Sign(SpriteRenderer sprite,MeshCollider[] surfaces)
    {
        Transform t = sprite.transform;
        var ray = new Ray(t.position-t.forward*1.1f,t.forward);
        float distance = float.PositiveInfinity;
        foreach(var surface in surfaces)
            if(surface.Raycast(ray,out var hit,1.7f)) distance = Mathf.Min(distance,hit.distance);
        if (float.IsInfinity(distance)) throw new Exception("Unattached marker "+t.name+" "+t.position);
        bool a = t.name.StartsWith("ASite",StringComparison.Ordinal);
        Color accent = a ? Azure : Coral;
        Vector3 center = ray.GetPoint(distance);
        bool ground = Mathf.Abs(t.forward.y)>.9f;
        bool zone = t.name=="ASite" || t.name=="BSite";
        if (!ground && center.x < -22 && t.forward.x>.9f && center.z>0) center.y=2.66f;
        if (!ground && center.x > 32 && t.forward.x<-.9f)
        {
            center.y=2.92f;
            if(!a) center.z=1.25f;
        }
        if(!zone) CheckMount(surfaces,center,t.right*(ground?1.69f:1.91f),t.up*(ground?.89f:1.05f),t.name);
        Frame(center,t.right,t.up);
        sprite.enabled = false;
        if (zone)
        {
            // The central cover cuts across A. Use the clear bay above it.
            if(a) center=new Vector3(19.96f,center.y,-35.44f);
            FloorMark(a,center+Vector3.up*.024f, a?Vector3.right:Vector3.back,3.65f,accent,White);
            return;
        }

        int dir=t.name.Contains("Right") ? 1 : -1;
        // Inset paint on the floor, a thin chassis and two mounting rails on walls.
        if(!ground)
        {
            Box(Steel,0,0,.022f,3.82f,1.91f,.044f);
            Box(Dark,0,-.98f,.014f,3.66f,.09f,.028f);
            for(int i=-1;i<=1;i+=2)
            {
                Box(Beam,1.79f*i,0,.051f,.087f,2.1f,.03f);
                Box(Dark,1.79f*i,.81f,.073f,.042f,.045f,.01f);
                Box(Dark,1.79f*i,-.81f,.073f,.042f,.045f,.01f);
            }
        }
        float z=ground?.016f:.078f;
        Line(Ink,-1.69f,0,1.69f,0,z,1.79f);
        // The large colour field reads at distance. Keep the arrow white on navy.
        Vector3 Panel(float x,float y) => P(x*dir,y,z+.008f);
        Face(accent, Panel(-1.69f,-.895f),Panel(-1.69f,.895f),
            Panel(.08f,.895f),Panel(-.21f,-.895f));
        Line(accent,.155f*dir,.89f,-.135f*dir,-.89f,z+.008f,.042f);
        Letter(a,-.89f*dir,0,z+.016f,1.15f,Ink);
        Line(White,.182f*dir,0,1.30f*dir,0,z+.014f,.20f);
        Line(White,.904f*dir,.48f,1.46f*dir,-.065f,z+.014f,.205f);
        Line(White,.904f*dir,-.48f,1.46f*dir,.065f,z+.014f,.205f);
        for(int j=0;j<3;j++)
            Line(accent,(1.22f+j*.14f)*dir,-.79f,(1.31f+j*.14f)*dir,-.62f,z+.014f,.071f);
    }

    // No arrow inside a site. Use the same stroke and colour as the approach plates.
    void SiteWall(MeshCollider[] surfaces, bool a, Vector3 center, Vector3 horizontal)
    {
        CheckMount(surfaces,center,horizontal*2.18f,Vector3.up*1.21f,a?"Zone A":"Zone B");
        Frame(center,horizontal,Vector3.up);
        var accent=a?Azure:Coral;
        Face(Ink,P(-1.67f,-1.21f,.012f),P(-1.20f,1.21f,.012f),
            P(1.67f,1.21f,.012f),P(1.20f,-1.21f,.012f));
        Letter(a,0,0,.025f,1.84f,accent);
        for(int i=-1;i<=1;i+=2)
        {
            for(int j=0;j<3;j++)
            {
                float x=(1.56f+j*.17f)*i;
                Line(accent,x-.235f,-1.2f,x+.235f,1.2f,.017f,.135f);
            }
        }
        Box(Steel,0,1.34f,.065f,2.25f,.14f,.13f);
        Box(Strip,0,1.32f,.134f,1.93f,.052f,.016f);
    }

    void Railing(float x,float y,float z,float width)
    {
        for (int i=0;i<=6;i++) Box(Steel,x+width*(i/6f-.5f),y+.56f,z,.062f,1.12f,.062f);
        Box(Beam,x,y+.53f,z,width,.05f,.05f);
        Box(Safety,x,y+1.12f,z,width,.075f,.075f);
    }

    void Aerial(float x,float y,float z)
    {
        Box(Steel,x,y+.66f,z,.88f,1.32f,.88f);
        Box(Beam,x,y+3,z,.16f,5,.16f);
        for(int i=0;i<3;i++)
        {
            Box(Dark,x,y+1.6f+i*1.21f,z,1.75f-i*.31f,.1f,.16f);
            Box(Porcelain,x-.72f+i*.15f,y+1.83f+i*1.21f,z,.18f,.65f,.28f);
        }
        Box(Coral,x,y+5.57f,z,.17f,.18f,.17f);
    }

    void Tower(Vector3 position,Vector3 axis,bool a)
    {
        Frame(position,axis,Vector3.up);
        Color accent=a?Azure:Coral;
        Box(Steel,0,5,0,7,14,7);
        Box(Porcelain,-2.75f,6,3.54f,1.6f,11,.34f);
        Box(Dark,0,10.9f,0,11,.74f,9);
        Box(Beam,0,11.4f,0,12,.26f,10);
        Box(Glass,0,12.85f,0,10.8f,2.6f,8.7f);
        for(int j=-3;j<=3;j++)
        {
            Box(Dark,j*1.77f,12.85f,4.4f,.12f,2.65f,.19f);
            if(j<3) Box(Strip,j*1.77f+.88f,13.78f,4.36f,1.27f,.055f,.04f);
        }
        Box(Dark,0,14.2f,0,12.6f,.44f,10);
        Box(Porcelain,0,14.62f,0,13,.48f,10.4f);
        Box(accent,0,14.59f,5.22f,9.2f,.14f,.06f);
        Box(Beam,1.5f,15.25f,-1.4f,5,.84f,4);
        Box(Safety,3.84f,15.84f,-1.4f,.8f,.33f,1);
        Aerial(-3.45f,14.84f,1);
        Railing(0,11.53f,4.9f,11.9f);
        Box(Dark,.65f,8.25f,3.57f,4,4.25f,.22f);
        Letter(a,.65f,8.25f,3.71f,2.73f,accent);
        for(int j=0;j<4;j++) Box(Beam,-2.74f,9.35f-j*.32f,3.75f,1,.13f,.1f);
        SaveMesh(a?"Relay A":"Relay B",true);
    }

    void Plant(Vector3 position,Vector3 axis,bool a)
    {
        Frame(position,axis,Vector3.up);
        Box(Beam,0,3.5f,0,21,10,9);
        Box(Dark,0,8.45f,0,22,.46f,10);
        Railing(-3,8.7f,4.8f,13);
        for (int i=0;i<3;i++)
        {
            float x=-6+i*4.2f;
            Box(Porcelain,x,9.79f,1,3.8f,2.2f,4);
            Box(Dark,x,9.7f,3.02f,3.2f,1.55f,.12f);
            for(int j=0;j<6;j++) Box(Steel,x,9.13f+j*.23f,3.15f,3.1f,.105f,.14f);
            Box(Beam,x,11,1,2.2f,.28f,2.2f);
        }
        for(int i=0;i<2;i++)
        {
            float h=6.25f+i*.7f;
            Box(i==0?Safety:Steel,0,h,4.8f,21.4f,.39f,.41f);
            for(int j=-4;j<=4;j++) Box(Dark,j*2.5f,h,4.8f,.13f,.53f,.55f);
        }
        Box(Steel,7,8.95f,0,4,5,6);
        Box(a?Azure:Coral,7,10.8f,3.05f,3.6f,.18f,.18f);
        Aerial(6.75f,11.45f,0);
        SaveMesh(a?"Plant East":"Plant West",true);
    }

    void Build(GameObject root)
    {
        var old=root.transform.Find(Group);
        if(old) Object.DestroyImmediate(old.gameObject);
        group=new GameObject(Group).transform;
        group.SetParent(root.transform,false);
        coating=AssetDatabase.LoadAssetAtPath<Material>(Art+"Facility.mat");
        if (!coating)
        {
            coating=new Material(AssetDatabase.LoadAssetAtPath<Shader>(Art+"Facility.shader"));
            AssetDatabase.CreateAsset(coating,Art+"Facility.mat");
        }
        Routes(root);

        // All structural masses are outside the playable bounds (x -50.5..49, z -49..50).
        Tower(new Vector3(15,0,-57),Vector3.left,true);
        Tower(new Vector3(22,0,58),Vector3.right,false);
        Plant(new Vector3(58,0,-19),Vector3.back,true);
        Plant(new Vector3(-59,0,18),Vector3.forward,false);
        BakeShade(root);
    }

    void Routes(GameObject root)
    {
        var surfaces = root.GetComponentsInChildren<MeshCollider>()
            .Where(c=>c.sharedMesh && c.sharedMesh.name.StartsWith("PrototypeMap",StringComparison.Ordinal)).ToArray();
        if(surfaces.Length==0) throw new Exception("Missing map geometry");
        var signs = root.GetComponentsInChildren<SpriteRenderer>(true).Where(s=>
            s.name.StartsWith("ASite",StringComparison.Ordinal) || s.name.StartsWith("BSite",StringComparison.Ordinal)).ToArray();
        if(signs.Length!=15) throw new Exception("Check route markers before rebuilding");
        foreach(var s in signs) Sign(s,surfaces);
        SiteWall(surfaces,true,new Vector3(15.48f,3.04f,-29),Vector3.right);
        SiteWall(surfaces,true,new Vector3(19.8f,3.04f,-46),Vector3.left);
        SiteWall(surfaces,false,new Vector3(14.5f,2.24f,33.5f),Vector3.forward);
        SiteWall(surfaces,false,new Vector3(31.5f,2.24f,32.4f),Vector3.back);
        SaveMesh("Route markers",false);

    }

    internal static void RefreshRoutes(GameObject root)
    {
        var pass=new TestMapFacilityAuthoring
        {
            group=root.transform.Find(Group),
            coating=AssetDatabase.LoadAssetAtPath<Material>(Art+"Facility.mat")
        };
        pass.Routes(root);
    }

    public static void Run()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Offline batch authoring only");
        var map=PrefabUtility.LoadPrefabContents(Map);
        try
        {
            new TestMapFacilityAuthoring().Build(map);
            PrefabUtility.SaveAsPrefabAsset(map,Map,out bool ok);
            if(!ok) throw new Exception("TestMap save failed");
        }
        finally { PrefabUtility.UnloadPrefabContents(map); }
        AssetDatabase.SaveAssets();
        Debug.Log("RANGE AUTHOR COMPLETE");
    }
    // Project only static surfaces along the match scene's sun ray. Store highest
    // occluder per texel, so ramps and raised decks receive the same light-space test.

    static void BakeShade(GameObject map)
    {
        var tex=BakeSun(map,Art+"RangeSun.asset",true);
        foreach(string name in new[]{"CeramicWall","BlueCover","StoneDeck"})
        {
            var mat=AssetDatabase.LoadAssetAtPath<Material>(Art+name+".mat");
            mat.SetTexture("_RangeSun",tex);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssetIfDirty(mat);
        }
    }
    internal static Texture2D BakeSun(GameObject map,string path,bool range=false,bool depot=false)
    {
        int Resolution=depot?2048:1024;
        var center=depot?new Vector2(100,144):Vector2.zero;
        float scale=depot?4:8;
        var pixels=new byte[Resolution*Resolution];
        foreach(var filter in map.GetComponentsInChildren<MeshFilter>())
        {
            if(!filter.sharedMesh || !filter.TryGetComponent<MeshRenderer>(out var renderer) ||
                !renderer.enabled || renderer.shadowCastingMode == ShadowCastingMode.Off) continue;
            if (range && !filter.name.StartsWith("PrototypeMap",StringComparison.Ordinal) &&
                (!renderer.sharedMaterial || renderer.sharedMaterial.shader.name!="Vector/Environment/Facility")) continue;
            if(!range && (!renderer.sharedMaterial || renderer.sharedMaterial.shader.name.Contains("Decal") ||
                renderer.sharedMaterial.shader.name.Contains("SpikeZone") || filter.GetComponentInParent<TMPro.TMP_Text>()))continue;
            if(depot && (filter.GetComponentInParent<PayloadTrainController>() ||
                filter.GetComponentInParent<LODGroup>() && filter.name.Contains("LOD1") ||
                filter.transform.parent.name.Contains("Item") || filter.name=="Departure gates"))continue;
            var verts=filter.sharedMesh.vertices;
            var tris=filter.sharedMesh.triangles;
            for(int i=0;i<verts.Length;i++)
            {
                var p=filter.transform.TransformPoint(verts[i]);
                verts[i]=new Vector3((p.x-.4195f*p.y-center.x)*scale+Resolution*.5f-.5f,(p.z+.7267f*p.y-center.y)*scale+Resolution*.5f-.5f,p.y);
            }
            for (int t=0;t<tris.Length;t+=3)
            {
                var a=verts[tris[t]]; var b=verts[tris[t+1]]; var c=verts[tris[t+2]];
                var u=b-a; var v=c-a;
                float det=u.x*v.y-u.y*v.x;
                if(Mathf.Abs(det)<.0001f) continue;
                int left=Mathf.Max(0,Mathf.CeilToInt(Mathf.Min(a.x,b.x,c.x)));
                int right=Mathf.Min(Resolution-1,Mathf.FloorToInt(Mathf.Max(a.x,b.x,c.x)));
                int bottom=Mathf.Max(0,Mathf.CeilToInt(Mathf.Min(a.y,b.y,c.y)));
                int top=Mathf.Min(Resolution-1,Mathf.FloorToInt(Mathf.Max(a.y,b.y,c.y)));
                for(int y=bottom;y<=top;y++)
                for(int x=left;x<=right;x++)
                {
                    float s=((x-a.x)*v.y-(y-a.y)*v.x)/det;
                    float r=((y-a.y)*u.x-(x-a.x)*u.y)/det;
                    if(s<0 || r<0 || s+r>1)continue;
                    int h=Mathf.Clamp(Mathf.RoundToInt((a.z+u.z*s+v.z*r+3)*10),0,255);
                    int index=y*Resolution+x;
                    if(h>pixels[index]) pixels[index]=(byte)h;
                }
            }
        }
        var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if(!tex)
        {
            tex=new Texture2D(Resolution,Resolution,TextureFormat.R8,false,true);
            tex.wrapMode=TextureWrapMode.Clamp;
            tex.filterMode=FilterMode.Bilinear;
            AssetDatabase.CreateAsset(tex,path);
        }
        tex.SetPixelData(pixels,0);
        tex.Apply(false);
        EditorUtility.SetDirty(tex);
        AssetDatabase.SaveAssetIfDirty(tex);
        Debug.Log("RANGE shadow texels "+pixels.Count(p=>p>0));
        return tex;
    }
}
#endif
