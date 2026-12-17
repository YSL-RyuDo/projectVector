#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using Object=UnityEngine.Object;

// Author once in the editor. Shared track, props and livery for gameplay, pick and results.
public sealed class FreightArt : MapSignGeometry
{
    const string Folder="Assets/ProjectVector/Shared/Maps/Art/Freight/";
    const string Target="Assets/ProjectVector/Shared/Maps/Prefabs/Train.prefab";
    static Material Finish(string key,int finish,Texture atlas=null)
    {
        string file=Folder+key+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(file);
        if(!mat){
            mat=new Material(Shader.Find("Vector/Environment/Freight"));
            AssetDatabase.CreateAsset(mat,file);
        }
        mat.SetFloat("_Finish",finish);
        if(atlas)mat.SetTexture("_BaseMap",atlas);
        EditorUtility.SetDirty(mat);
        return mat;
    }
    public static void Build()
    {
        if(!Application.isBatchMode)throw new System.InvalidOperationException();
        var map=PrefabUtility.LoadPrefabContents(Target);
        try{
            Dress(map);
            PrefabUtility.SaveAsPrefabAsset(map,Target);
        }finally{PrefabUtility.UnloadPrefabContents(map);}
        TrainIntegration.InstallPresentation();
    }
    public static void Dress(GameObject map)
    {
        if(!AssetDatabase.IsValidFolder(Folder.TrimEnd('/')))
            AssetDatabase.CreateFolder("Assets/ProjectVector/Shared/Maps/Art","Freight");
        var train=map.GetComponentInChildren<PayloadTrainController>();
        var path=train.GetComponent<TrainPath>();
        path.BuildPath();
        var source=AssetDatabase.LoadAssetAtPath<Material>("Assets/ThirdParty/FPS_Bundle/FPS_Map4/Materials/LowPolyFPS5_MAIN.mat");
        var atlas=source.GetTexture("_BaseMap");
        if(!atlas)throw new System.InvalidOperationException("Missing railway atlas");
        var mats=new[]{Finish("Slabs",0),Finish("Depot",1,atlas),Finish("Hauler",2,atlas),
            Finish("Signal",3),Finish("Ballast",4),Finish("Machinery",5,atlas)};
        foreach(var r in map.GetComponentsInChildren<MeshRenderer>())
        {
            var t=r.transform;
            int id=r==train.LocomotiveA.GetComponent<MeshRenderer>()||r==train.LocomotiveB.GetComponent<MeshRenderer>()?2:
                r.bounds.size.x>240?0:t.name.StartsWith("Wall") || t.name.StartsWith("Building") ||
                t.name.StartsWith("House") && r.bounds.size.y>2?1:5;
            var slots=r.sharedMaterials;
            for(int k=0;k<slots.Length;k++)
                if(slots[k] && (slots[k].name=="LowPolyFPS5_MAIN" || id==0 && slots[k].name=="Black"))
                    slots[k]=mats[id];
            r.sharedMaterials=slots;
        }
        var art=new FreightArt{group=map.transform,coating=mats[3]};
        art.Track(path,mats[4]);
        art.Portals(path);
        art.Supplies(map);
        var sky=AssetDatabase.LoadAssetAtPath<Material>(Folder+"Dawn.mat");
        if(!sky){
            sky=new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/ProjectVector/Shared/Maps/Art/Regions/City Sky.mat"));
            AssetDatabase.CreateAsset(sky,Folder+"Dawn.mat");
        }
        sky.SetColor("_Horizon",new Color(.99f,.81f,.63f));
        sky.SetColor("_Ridge",new Color(.48f,.53f,.61f));
        sky.SetColor("_Zenith",new Color(.11f,.34f,.60f));
        EditorUtility.SetDirty(sky);
        var info=new SerializedObject(map.GetComponent<MapInfo>());
        info.FindProperty("matchSky").objectReferenceValue=sky;
        info.ApplyModifiedPropertiesWithoutUndo();
        var shade=TestMapFacilityAuthoring.BakeSun(map,Folder+"Sun.asset",depot:true);
        foreach(var m in mats){m.SetTexture("_Shade",shade);EditorUtility.SetDirty(m);}
        AssetDatabase.SaveAssets();
    }

    void Track(TrainPath path,Material bed)
    {
        var p=new List<Vector3>();var uv=new List<Vector2>();var tris=new List<int>();
        int count=Mathf.CeilToInt(path.TotalLength/.75f);
        for(int i=0;i<=count;i++){
            float s=path.TotalLength*i/count;
            Vector3 pos=path.GetPosition(s);
            var right=Vector3.Cross(Vector3.up,path.GetDirection(s)).normalized;
            foreach(float offset in new[]{-2.04f,2.04f}){
                p.Add(group.InverseTransformPoint(pos+right*offset+Vector3.up*.015f));
                uv.Add(new Vector2(offset,s));
            }
            int a=i*2;
            if(i>0)tris.AddRange(new[]{a-2,a,a-1,a-1,a,a+1});
        }
        string file=Folder+"Track.asset";
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(file);
        if(!mesh){mesh=new Mesh();AssetDatabase.CreateAsset(mesh,file);}
        mesh.Clear();mesh.SetVertices(p);mesh.SetUVs(0,uv);mesh.SetTriangles(tris,0);mesh.RecalculateNormals();
        EditorUtility.SetDirty(mesh);
        var obj=group.Find("Track bed");
        if(!obj)obj=new GameObject("Track bed",typeof(MeshFilter),typeof(MeshRenderer)).transform;
        obj.SetParent(group,false);
        obj.GetComponent<MeshFilter>().sharedMesh=mesh;
        obj.GetComponent<MeshRenderer>().sharedMaterial=bed;
    }

    void Portals(TrainPath path)
    {
        var amber=Paint("ffac36",.8f);
        // Keep the central arch clear of the pick camera at the approach fence.
        for(float s=12;s<path.TotalLength;s+=34)
        {
            var center=path.GetPosition(s);
            var right=Vector3.Cross(Vector3.up,path.GetDirection(s)).normalized;
            var rail=s<path.TotalLength/2?Coral:Azure;
            Frame(center,right,Vector3.up);
            foreach(int side in new[]{1,-1}){
                Box(Steel,side*5.92f,3.4f,0,.26f,6.8f,.32f);
                Box(Dark,side*5.92f,.66f,0,.39f,1.32f,.44f);
                for(int b=0;b<3;b++) Box(Safety,side*5.92f,.42f+b*.3f,0,.4f,.12f,.45f);
                Box(Dark,side*2.39f,5.16f,0,.48f,1.04f,.47f);
                Box(amber,side*2.39f,5.39f,0,.27f,.26f,.49f);
                Box(rail,side*2.39f,4.94f,0,.27f,.26f,.49f);
                Box(Safety,side*4.18f,5.68f,0,2.26f,.2f,.48f);
            }
            Box(Dark,0,6.78f,0,12.3f,.18f,.43f);
            Box(Steel,0,5.68f,0,12.3f,.22f,.45f);
            for(int j=0;j<12;j++){
                float y=j%2==0?5.74f:6.72f;
                Line(Beam,j-6,y,j-5,12.46f-y,.11f,.14f);
                Line(Steel,j-5,12.46f-y,j-6,y,-.11f,.14f);
            }
            Box(Dark,0,6.21f,0,3.85f,1.25f,.52f);
            foreach(int side in new[]{1,-1}){
                Frame(center,right*side,Vector3.up);
                Letter(side<0,0,6.21f,.28f,.85f,side<0?Azure:Coral);
                foreach(float x in new[]{-1.56f,-1.1f,.72f,1.18f}){
                    Line(White,x,5.88f,x+.31f,6.22f,.28f,.14f);
                    Line(White,x+.31f,6.2f,x,6.54f,.28f,.14f);
                }
            }
        }
        SaveMesh("Signal bridges",true,Folder);
    }
    void Supplies(GameObject map)
    {
        foreach(var item in map.GetComponentInChildren<PayloadHudController>(true).pickups){
            bool med=item.name.Contains("Recovery");
            var model=item.transform.Find("Model");
            if(!model)continue;
            model.GetComponent<MeshRenderer>().enabled=false;
            group=item.transform;
            var bright=med?Paint("39ffab",1):Azure;
            Frame(group.position,Vector3.right,Vector3.up);
            Box(Dark,0,.29f,0,.62f,.52f,.62f);
            Box(bright,0,.10f,0,.64f,.05f,.64f);
            Box(Steel,0,.55f,0,.65f,.09f,.65f);
            Box(bright,0,.595f,0,.52f,.018f,.52f);
            for(int i=0;i<4;i++){
                Frame(group.position,Quaternion.Euler(0,90*i,0)*Vector3.right,Vector3.up);
                if(med){
                    Box(bright,0,.315f,.319f,.105f,.3f,.016f);
                    Box(bright,0,.315f,.32f,.30f,.105f,.016f);
                }else for(int k=0;k<2;k++){
                    float y=.19f+k*.14f;
                    Line(bright,-.16f,y,0,y+.104f,.32f,.072f);
                    Line(bright,0,y+.104f,.16f,y,.32f,.072f);
                }
            }
            SaveMesh(med?"Aid":"Boost",false,Folder);
        }
    }

    public static void ResultStage(GameObject prefab,Vector3 focus,Quaternion look)
    {
        var scene=EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Results/Scenes/Result.unity");
        var stage=Object.FindFirstObjectByType<ResultCharacterStage>();
        System.Array.Resize(ref stage.maps,5);
        var view=stage.maps[4];
        if(!view)view=(GameObject)PrefabUtility.InstantiatePrefab(prefab,stage.maps[0].transform.parent);
        // Place the same static rail depot used in pick behind the result model.
        var sight=Quaternion.LookRotation(new Vector3(-1,0,-.49f));
        var mount=stage.transform;
        view.transform.rotation=mount.rotation*Quaternion.Inverse(sight)*look;
        Vector3 eye=focus+new Vector3(13.6f,0,4.56f);
        view.transform.position=mount.TransformPoint(new Vector3(.68f,0,-2.3f)+
            Quaternion.Inverse(sight)*(focus-look*Vector3.forward*8-eye));
        view.SetActive(false);
        stage.maps[4]=view;
        EditorUtility.SetDirty(stage);
        EditorSceneManager.SaveScene(scene);
    }
}
#endif
