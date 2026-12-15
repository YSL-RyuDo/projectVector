#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Sign locations are in gameplay prefab space, independent of the pick camera.
public sealed class MapSignAuthoring : MapSignGeometry
{
    const string Root = "Assets/ProjectVector/Shared/Maps/";
    const string Folder = Root+"Art/Wayfinding/";
    const string Group = "Wayfinding";
    static readonly Vector3 North=Vector3.forward, South=Vector3.back, East=Vector3.right;
    static readonly Color Sand=Paint("ffe6b4",.68f), Timber=Paint("5e3828",.5f),
        Glaze=Paint("163b49",.77f), Ochre=Paint("ffc043",.9f);
    string map;
    internal Action<Vector3,Vector3,string> inspect;
    int index;
    Color Accent(bool a) => map=="Desert" ? (a?Paint("49d4e0",.9f):Paint("ff7045",.93f)) : a?Azure:Coral;

    void Arrow(int dir,float x,float y,float z,Color paint)
    {
        Line(paint,x-.51f*dir,y,x+.46f*dir,y,z,.18f);
        Line(paint,x+.04f*dir,y+.44f,x+.55f*dir,y-.06f,z,.19f);
        Line(paint,x+.04f*dir,y-.44f,x+.55f*dir,y+.06f,z,.19f);
    }

    // dir is screen-left or screen-right when facing the plate. Zero marks arrival.
    void Board(bool a,float x,float y,float z,Vector3 face,int dir,float scale=1)
    {
        if(inspect!=null)
        {
            inspect(new Vector3(x,y,z),face,(++index)+(a?"A":"B"));
            return;
        }
        var accent=Accent(a);
        float w=dir==0?1.01f:1.59f;
        Frame(new Vector3(x,y,z),Vector3.Cross(face,Vector3.up)*scale,Vector3.up*scale);
        float letter=-.72f*dir;
        if(map=="City")
        {
            // A transit enamel panel, satin frame and narrow light under the hood.
            Box(Dark,0,0,.045f,w*2+.14f,1.73f,.09f);
            Box(Beam,0,.87f,.09f,w*2+.22f,.065f,.19f);
            Line(Strip,-w+.16f,.79f,w-.16f,.79f,.11f,.035f);
            Line(Ink,-w,0,w,0,.093f,1.54f);
            Line(accent,letter-.72f,0,letter+.72f,0,.1f,1.38f);
            Letter(a,letter,0,.115f,1.02f,Ink);
            if(dir!=0) Arrow(dir,.78f*dir,0,.116f,White);
        }
        else if(map=="Desert")
        {
            // Painted ceramic and lozenge border on a timber back.
            Box(Timber,0,0,.085f,w*2+.16f,1.77f,.17f);
            Line(Sand,-w,0,w,0,.175f,1.6f);
            Line(Glaze,-w+.058f,0,w-.058f,0,.18f,1.48f);
            for(int i=-1;i<=1;i+=2)
            for(int k=-3;k<=3;k++)
            {
                float px=k*.21f, py=.657f*i;
                Face(k%2==0?Sand:accent,P(px-.083f,py,.186f),P(px,py+.056f,.186f),
                    P(px+.083f,py,.186f),P(px,py-.056f,.186f));
            }
            Letter(a,letter,0,.19f,.96f,accent);
            if(dir!=0) Arrow(dir,.74f*dir,0,.19f,Sand);
        }
        else
        {
            // Galvanised framing and a black/yellow safety skirt.
            Box(Steel,0,0,.088f,2*w+.15f,1.78f,.176f);
            Line(Ink,-w,0,w,0,.18f,1.67f);
            Line(accent,-w,.77f,w,.77f,.19f,.085f);
            for(float i=-w+.06f;i<w-.19f;i+=.28f)
                Line(Ochre,i,-.79f,i+.13f,-.63f,.19f,.104f);
            Letter(a,letter,.05f,.195f,1.04f,accent);
            if(dir!=0) Arrow(dir,.75f*dir,.05f,.195f,White);
            for(int i=-1;i<=1;i+=2)
                Box(Beam,i*(w-.08f),.56f,.2f,.075f,.075f,.04f);
        }
    }

    void Floor(bool a,float x,float y,float z,Vector3 approach,float size)
    {
        if(inspect!=null)
        {
            inspect(new Vector3(x,y,z),approach,a?"A":"B");
            return;
        }
        FloorMark(a,new Vector3(x,y+.018f,z),approach,size,Accent(a),map=="Desert"?Sand:White);
    }

    void City()
    {
        // North split, centre bypasses and the two exits from the southern alley.
        Board(false,.03f,2.07f,21.31f,North,-1);
        Board(true,-3.97f,2.07f,21.31f,North,1);
        Board(true,-30,2.02f,-2.79f,North,-1);
        Board(false,28,2.02f,-.79f,North,-1);
        Board(true,-8.8f,1.86f,-18.21f,South,-1);
        Board(false,5.9f,1.86f,-21.21f,South,1);
        Board(true,-26,2.02f,-28.79f,North,0,1.32f);
        Board(false,27.5f,2.02f,-15.21f,South,0,1.32f);
        if(inspect==null)
        {
            Frame(new Vector3(-1.43f,.017f,-22.35f),East,North);
            Arrow(-1,0,0,0,Azure);
            Letter(true,1.25f,0,0,1,Azure);
            Frame(new Vector3(1.6f,.017f,-24.18f),East,North);
            Arrow(1,0,0,0,Coral);
            Letter(false,-1.25f,0,0,1,Coral);
        }
        Floor(true,-24.81f,0,-22.54f,South,3.64f);
        Floor(false,27.96f,0,-23.92f,South,3.48f);
    }

    void Desert()
    {
        Board(true,-15.72f,1.65f,17.49f,North,1,.87f);
        Board(false,2.55f,2.05f,9.02f,North,-1,.78f);
        Board(true,-33.9f,1.86f,2.61f,North,-1,.98f);
        Board(false,11.4f,1.74f,-7.83f,North,-1,.96f);
        Board(true,-13.65f,2.2f,-39.48f,South,-1,.87f);
        Board(false,2.6f,2.15f,-38.3f,South,1,.91f);
        Board(true,-23.3f,2.22f,-6.83f,South,0,1.12f);
        Board(false,11.53f,2.3f,-24.5f,East,0,1.25f);
        Floor(true,-25.14f,-.57f,-10.8f,North,3.42f);
        Floor(false,29.32f,-.14f,-19.78f,East,3.04f);
    }

    void Construction()
    {
        Board(true,-1.42f,.94f,-37.36f,South,-1,.71f);
        Board(false,1.42f,.94f,-37.36f,South,1,.71f);
        Board(true,-1.42f,.94f,38.36f,North,1,.71f);
        Board(false,1.42f,.94f,38.36f,North,-1,.71f);
        Board(true,-31.3f,2.22f,-27.09f,South,-1);
        Board(false,21.7f,2.22f,-35.09f,South,1);
        Board(true,-28,2.35f,30.9f,South,0,1.33f);
        Board(false,30,2.35f,35.9f,South,0,1.33f);
        Floor(true,-29,0,18.97f,North,4.12f);
        Floor(false,29.42f,0,26.61f,North,3.97f);
    }

    static void MatchWorksPaint(GameObject root)
    {
        var renderers=root.GetComponentsInChildren<MeshRenderer>(true);
        Material Find(string key) => renderers.First(r=>r.name==key).sharedMaterial;
        var blue=Find("B_DockCrossBeam");
        var orange=Find("ServiceDoorHeader");
        foreach(var r in renderers)
        {
            if(r.name=="SectorStripe")
            {
                if(r.transform.position.x < -15) r.sharedMaterial=blue;
                if(r.transform.position.x > 12) r.sharedMaterial=orange;
            }
            if(r.name=="A_SiteEdge" || r.name=="A_DefaultCover" || r.name=="A_EntryCover") r.sharedMaterial=blue;
            if(r.name=="B_SiteEdge" || r.name=="B_DefaultCover" || r.name=="B_EntryCover") r.sharedMaterial=orange;
        }
        foreach(var t in root.GetComponentsInChildren<TMPro.TextMeshPro>(true))
        {
            bool a=t.text=="A" || t.text.StartsWith("A ");
            if(!a && !(t.text=="B" || t.text.StartsWith("B "))) continue;
            if(t.text.Length==1 && t.transform.position.z>0) t.enabled=false;
            else t.color=a?new Color32(47,193,240,255):new Color32(255,116,66,255);
        }
    }

    void Author(GameObject root)
    {
        if(map=="TestMap")
        {
            TestMapFacilityAuthoring.RefreshRoutes(root);
            return;
        }
        var old=root.transform.Find(Group);
        group=old ? old : new GameObject(Group).transform;
        if (!old) group.SetParent(root.transform,false);
        coating=AssetDatabase.LoadAssetAtPath<Material>(Art+"Facility.mat");
        if (!coating) throw new InvalidOperationException("Missing sign finish");
        var labels=root.GetComponentsInChildren<SpriteRenderer>(true)
            .Where(s=>s.name=="ASite" || s.name=="BSite").ToArray();
        if (map!="Construction" && labels.Length!=2) throw new InvalidOperationException("Site anchors changed");
        foreach(var s in labels) s.enabled=false;
        if(map=="Construction") MatchWorksPaint(root);
        Layout();
        SaveMesh(map+" Signs", false, Folder);
    }

    internal static void Inspect(string key,Action<Vector3,Vector3,string> visit)
    {
        new MapSignAuthoring {map=key,inspect=visit}.Layout();
    }

    void Layout()
    {
        switch(map)
        {
            case "City": City(); break;
            case "Desert": Desert(); break;
            case "Construction": Construction(); break;
            default: throw new ArgumentException(map);
        }
    }

    public static void Run()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Offline map authoring only");
        if(!AssetDatabase.IsValidFolder(Folder.TrimEnd('/')))
            AssetDatabase.CreateFolder(Root+"Art","Wayfinding");
        foreach(var key in new[]{"City","Desert","Construction","TestMap"})
        {
            var path=Root+"Prefabs/"+key+".prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                // The Desert source has a staging offset. MatchManager resets position
                // and rotation on spawn, so author in that space without saving it.
                var pos=root.transform.position;
                var rot=root.transform.rotation;
                root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                new MapSignAuthoring {map=key}.Author(root);
                root.transform.SetPositionAndRotation(pos,rot);
                if(key=="TestMap") continue; // update the existing mesh in place
                PrefabUtility.SaveAsPrefabAsset(root,path,out bool ok);
                if(!ok) throw new Exception("Unable to save "+key);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        AssetDatabase.SaveAssets();
    }
}
#endif
