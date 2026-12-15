#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using System;
using System.Linq;
using System.Collections.Generic;
using Object=UnityEngine.Object;

public sealed class RegionAuthoring : MapSignGeometry
{
    const string Root="Assets/ProjectVector/Shared/Maps/";
    const string Folder=Root+"Art/Regions/";
    static readonly string[] Keys={"TestMap","City","Construction","Desert"};
    static Material Make(string name,Shader shader)
    {
        string path=Folder+name+".mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat){mat=new Material(shader);AssetDatabase.CreateAsset(mat,path);}
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // Distant silhouettes only. No new colliders or changes to paths or sightlines.
    // Non-playable structures stay outside every movement and spawn volume.
    // Position them on one horizon only so they also serve as a compass.
    void Landmark(string key)
    {
        Frame(new Vector3(0,0,-70),Vector3.left,Vector3.up);
        if(key=="Construction")
        {
            // Fixed tower crane, counterweight, lattice jib, cabin and suspended hook.
            var orange=Paint("f6a028",.48f);
            for(int k=0;k<2;k++)
            {
                Frame(new Vector3(k==0?18:-31,0,k==0?-67:66),k==0?Vector3.left:Vector3.right,Vector3.up);
                int h=k==0?36:25;
                foreach(int d in new[]{-1,1})
                {
                    Box(orange,d*1.05f,h*.5f,0,.32f,h,1.3f);
                    for(int j=0;j<h;j+=3)Line(orange,d,j,-d,j+3,.72f,.17f);
                }
                Box(Ink,0,h,0,4,1.2f,3);
                Box(Glass,2,h+1,0,2.4f,2.5f,2.5f);
                Box(White,2,h+2.2f,0,2.7f,.28f,3);
                Box(Steel,-11,h+1,0,5,2,3.4f);
                for(int j=0;j<2;j++)
                    Box(orange,11,h+2.5f+j*1.65f,0,50,.29f,1.5f);
                for(int j=-14;j<36;j+=2)
                    Line(orange,j,h+2.5f,j+2,h+4.15f,.65f,.18f);
                Line(orange,-2,h+4,0,h+10,0,.36f);
                Line(orange,2,h+4,0,h+10,0,.36f);
                foreach(int x in new[]{-12,16,33})Line(Steel,0,h+10,x,h+4,0,.17f);
                Box(Coral,0,h+10.2f,0,.55f,.56f,.55f);
                for(int j=-1;j<=1;j+=2)Box(Steel,24+j*.44f,h-3,0,.11f,11,.11f);
                Box(orange,24,h-9,0,1.4f,1.4f,1.1f);
            }
        }
        else if(key=="City")
        {
            var blue=Paint("244559",.3f);
            for(int d=-1;d<=1;d+=2)
            {
                int height=52+d*5;
                Box(blue,d*13,height/2f,0,11,height,9);
                for(int row=2;row<height;row+=2)
                    Box(Paint("7caec2",.58f),d*13,row,4.52f,10,1.35f,.16f);
                foreach(int x in new[]{-5,0,5})Box(Steel,d*13+x,height/2f,4.65f,.34f,height,.38f);
                Box(Azure,d*13,height,0,11,.48f,9);
                Box(White,d*18,height-9,4.94f,.3f,17,.38f);
            }
            Box(Glass,0,33,0,18,4,6);
            Box(Strip,0,31,0,18,.32f,6.2f);
            for(int x=-8;x<=6;x+=2)Line(White,x,31,x+2,35,3.2f,.16f);
            Box(White,13,61,0,.23f,11,.23f);
            Box(Coral,13,67,0,.56f,.6f,.56f);
        }
        else if(key=="Desert")
        {
            var clay=Paint("b66c48",.35f);
            var lime=Paint("ebc391",.42f);
            var turquoise=Paint("287f83",.5f);
            // Stepped aqueduct with a recessed span and windcatchers.
            for(int i=-4;i<=4;i++)
            {
                float x=i*13;
                Box(clay,x,8,0,4,16,6);
                for(int j=0;j<5;j++)Box(lime,x,16+j,0,5+j*1.8f,1,6);
                Box(clay,x,22,0,13,2,6);
                Box(lime,x,23,0,13,.48f,6.4f);
                if(i%3==0)
                {
                    Box(lime,x,27,0,5,10,5);
                    Box(turquoise,x,32,0,5.5f,1.1f,5.5f);
                    for(int k=-1;k<=1;k++)Box(Dark,x+k*1.25f,29,2.56f,.72f,3.7f,.1f);
                }
            }
        }
        else
        {
            // Alpine tracking station. The ring is oriented toward mid.
            Box(Steel,0,9,0,14,18,12);
            Box(White,0,18,0,16,2,13);
            Box(Glass,0,15,6.05f,13,2,.12f);
            Box(Ink,0,22,0,3,8,3);
            for(int i=0;i<32;i++)
            {
                float a=i*Mathf.PI/16,b=a+Mathf.PI/16;
                float x=10*Mathf.Cos(a),y=33+9*Mathf.Sin(a);
                Line(Porcelain,x,y,10*Mathf.Cos(b),33+9*Mathf.Sin(b),0,.86f);
                if(i%4==0)Line(Beam,x,y,0,33,0,.48f);
            }
            Box(Azure,0,33,0,3,3,2);
        }
    }

    void Skyline(string key)
    {
        coating=AssetDatabase.LoadAssetAtPath<Material>(Art+"Facility.mat");
        var fog=Paint(key=="Desert"?"af7651":"7195ad",.82f);
        var panes=Paint("bddbe3",.85f);
        var steel=Paint("547285",.7f);
        var sand=Paint("c68955",.7f);
        var signal=Paint("ffd084",1);
        var rng=new System.Random(87);
        for(int k=0;k<4;k++)
        {
            var dir=Quaternion.Euler(0,90*k,0)*Vector3.forward;
            Frame(dir*82,Vector3.Cross(-dir,Vector3.up),Vector3.up);
            if(key=="City")
            {
                // Separated blocks with a recessed second row across the water.
                for(int j=-6;j<=6;j++)
                {
                    float x=j*12, z=rng.Next(-9,6), w=rng.Next(7,12);
                    float h=8+3*rng.Next(1,Mathf.Abs(j-2)<3?12:7);
                    var stone=Color.Lerp(steel,fog,(float)rng.NextDouble());
                    if(j%3==0) Box(Color.Lerp(fog,panes,.36f),x+5,h*.58f,-18,14,h*1.16f,10);
                    Box(stone,x,h/2,z,w,h,8);
                    Box(steel,x-w*.32f,h*.5f,z+4,w*.13f,h+.5f,1);
                    Box(panes,x,h,z,w+.32f,.42f,8.3f);
                    Box(stone,x+1,h+1,z,w*.53f,2,5);
                    if(j%2==0) Box(k%2==0?signal:Strip,x+1,h+2,z,w*.54f,.42f,5.1f);
                    for(float y=6;y<h-1;y+=3)
                    {
                        Box(Color.Lerp(steel,panes,.37f),x+w*.1f,y,z+4,w*.69f,1.5f,.18f);
                        for(int bay=0;bay<4;bay++)
                            if(rng.Next(3)>0) Box(rng.Next(7)==0?signal:panes,x+w*(bay*.17f-.15f),y,z+4.12f,w*.135f,1.26f,.1f);
                    }
                }
                if(k%2==0)
                {
                    // Suspension viaduct seen through the gaps in the station.
                    Box(steel,0,12,15,136,1.5f,4);
                    Box(panes,0,12.6f,17,136,.26f,.24f);
                    for(int side=-1;side<=1;side+=2){
                        float x=side*27;
                        Box(steel,x,17,15,2,34,4);
                        Box(signal,x,33,15,2.2f,1,4.2f);
                        for(int b=-5;b<=5;b++)if(b!=0)
                            Line(panes,x,31-Mathf.Abs(b),x+b*5,12.6f,16,.17f);
                    }
                }
            }
            else if(key=="Desert")
            {
                // Wind-eroded strata behind the oasis, with broad gaps to the ridge.
                for(int j=-4;j<=4;j++){
                    if((j+k)%4==0)continue;
                    float h=rng.Next(11,26), x=j*18, z=rng.Next(-11,3);
                    for(int l=0;l<5;l++){
                        float width=24-2.7f*l+rng.Next(-2,3);
                        Box(Color.Lerp(fog,sand,l*.19f),x,h*(.1f+.2f*l),z,width,h*.202f,17-l*2);
                        if(l==3)Box(sand,x,h*.78f,z,width+.6f,h*.05f,12);
                        x+=rng.Next(-2,3);
                    }
                }
                if(k!=2){
                    var glaze=Paint("288b88",.56f);
                    float x=18*k-22;
                    Box(sand,x,14,9,5,28,5);
                    Box(glaze,x,27,9,5.25f,1.5f,5.25f);
                    Box(Porcelain,x,28,9,6,.38f,6);
                    for(int j=-1;j<=1;j+=2)Box(sand,x+j*1.7f,30,9,.54f,4,4);
                    Box(sand,x,32,9,4.5f,.63f,4.5f);
                    for(int t=0;t<5;t++){
                        float width=4.25f*Mathf.Sqrt(1-t*t/25f);
                        Box(glaze,x,32.6f+.44f*t,9,width,.45f,width);
                    }
                    Box(signal,x,35,9,.19f,3,.19f);
                }
            }
            else if(key=="Construction")
            {
                var tarp=Paint("258083",.5f);
                for(int i=-4;i<=4;i++){
                    float x=i*18,z=rng.Next(-10,4);
                    int levels=rng.Next(2,8);
                    float top=levels*3.5f;
                    Box(steel,x-3,top/2,z-1,5,top+5,8);
                    for(int n=0;n<=levels;n++)
                        Box(fog,x,n*3.5f,z,17,.58f,10);
                    for(int n=-2;n<=2;n++)
                        Box(steel,x+n*3.8f,top/2,z+4,.64f,top+3,.68f);
                    Box(Safety,x,top-.28f,z+5.1f,17,.28f,.16f);
                    float net=x+(i%2==0?-4:4);
                    Box(tarp,net,top-3.7f,z+5.14f,8,6.7f,.13f);
                    for(int j=-1;j<=1;j++)Box(fog,net+j*3.8f,top-3.7f,z+5.27f,.16f,6.7f,.13f);
                    if(i%3==0)for(int j=-1;j<=1;j+=2)
                        Line(panes,x-7*j,top-7,x+7*j,top-.5f,z+5.42f,.22f);
                }
            }
            else
            {
                // Twin radio masts above the alpine range.
                for(int j=-1;j<=1;j+=2)
                {
                    float x=j*(27+5*k);
                    for(int n=0;n<8;n++){
                        float y=3+n*4;
                        var color=n%2==0?White:Coral;
                        Box(color,x-1,y,0,.23f,4,.23f);
                        Box(color,x+1,y,0,.23f,4,.23f);
                        Line(color,x-j,y-2,x+j,y+2,.1f,.2f);
                        Line(color,x+j,y-2,x-j,y+2,.1f,.2f);
                    }
                    Box(steel,x,33,0,5,.5f,3);
                    Box(steel,x,36,0,.25f,6,.25f);
                    Box(signal,x,39,0,.56f,.58f,.56f);
                    if((k%2==0)==(j==1)){
                        Box(steel,x,27,0,8,.4f,4);
                        Box(Dark,x,29,0,5,3,3);
                        Box(panes,x,29.5f,1.56f,4.9f,1.2f,.16f);
                        Box(White,x,30.6f,0,6,.37f,4);
                        Line(steel,x-4,27,x-1,23,0,.4f);
                        Line(steel,x+4,27,x+1,23,0,.4f);
                    }
                }
            }
        }
        if(key=="TestMap")
        {
            Frame(Vector3.zero,Vector3.right,Vector3.up);
            Box(steel,0,-2.55f,0,190,2,190);
            for(int side=0;side<4;side++)
            {
                var outward=Quaternion.Euler(0,90*side,0)*Vector3.forward;
                Frame(outward*82,Vector3.Cross(-outward,Vector3.up),Vector3.up);
                for(int j=-1;j<=1;j+=2)
                {
                    float x=j*(27+5*side);
                    Box(Dark,x,-.27f,0,8,3,8);
                    Box(White,x,1.23f,0,8,.25f,8);
                }
                for(int j=-5;j<=5;j++)
                {
                    float h=rng.Next(3,11);
                    Box(fog,j*13,h/2-1,14,12,h,8);
                    Box(White,j*13,h-1,14,12,.32f,8);
                    Box(steel,j*13,h-2.35f,18.1f,11,.87f,.23f);
                }
            }
        }
        Landmark(key);
        SaveMesh(key+" Horizon",false,Folder);
    }

    void Install(string key,int index,GameObject root)
    {
        var original=root.transform.position;
        root.transform.position=Vector3.zero;
        group=root.transform.Find("Regional skyline");
        if(!group){group=new GameObject("Regional skyline").transform;group.SetParent(root.transform,false);}
        Skyline(key);
        if(key=="City")
            foreach(var sun in root.GetComponentsInChildren<Light>())
                if(sun.type==LightType.Directional)sun.enabled=false;
        if(key!="TestMap") Finish(root,key);
        var sky=Make(key+" Sky",AssetDatabase.LoadAssetAtPath<Shader>(Art+"AlpineSky.shader"));
        Color Hex(string s){ColorUtility.TryParseHtmlString("#"+s,out var c);return c;}
        sky.SetColor("_Zenith",Hex(new[]{"3079bc","217ab8","396790","297fb4"}[index]));
        sky.SetColor("_Horizon",Hex(new[]{"deeff7","d2e4ed","ffd7ab","f7dfbd"}[index]));
        sky.SetColor("_Ridge",Hex(new[]{"527486","68899e","847c7e","ba835c"}[index]));
        sky.SetColor("_Snow",Hex(new[]{"fff7e3","f6fbff","ffecdd","ffe6c2"}[index]));
        var audio=group.TryGetComponent<AudioSource>(out var existingAudio)?existingAudio:group.gameObject.AddComponent<AudioSource>();
        audio.clip=AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/ProjectVector/Shared/Audio/Match/"+key+".wav");
        if(!audio.clip)throw new Exception(key+" ambience");
        audio.playOnAwake=false;audio.loop=true;audio.volume=new[]{.17f,.2f,.16f,.22f}[index];audio.spatialBlend=0;
        var volume=group.TryGetComponent<Volume>(out var existingVolume)?existingVolume:group.gameObject.AddComponent<Volume>();
        var path=Folder+key+" Grade.asset";
        var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if(!profile){
            profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,path);
            var grade=profile.Add<ColorAdjustments>();
            AssetDatabase.AddObjectToAsset(grade,profile);
        }
        profile.TryGet(out ColorAdjustments correction);
        correction.contrast.Override(new[]{4f,7f,5f,6f}[index]);
        correction.saturation.Override(new[]{3f,6f,2f,3f}[index]);
        correction.colorFilter.Override(Hex(new[]{"f7fbff","f9fdff","fff8ed","fffaee"}[index]));
        EditorUtility.SetDirty(profile);EditorUtility.SetDirty(correction);
        volume.enabled=false;volume.sharedProfile=profile;volume.priority=-5;volume.weight=.68f;volume.isGlobal=true;
        var data=new SerializedObject(root.GetComponent<MapInfo>());
        data.FindProperty("ambience").objectReferenceValue=audio;
        data.FindProperty("atmosphere").objectReferenceValue=volume;
        data.FindProperty("matchSky").objectReferenceValue=sky;
        data.ApplyModifiedPropertiesWithoutUndo();
        root.transform.position=original;
    }
    static void Finish(GameObject root,string key)
    {
        var shade=TestMapFacilityAuthoring.BakeSun(root,Folder+key+" Sun.asset");
        var shader=AssetDatabase.LoadAssetAtPath<Shader>(Folder+"RegionalSurface.shader");
        var materials=new Dictionary<string,Material>();
        foreach(var r in root.GetComponentsInChildren<MeshRenderer>())
        {
            var source=r.sharedMaterial;
            if(!source || r.sharedMaterials.Length!=1)continue;
            if(source.shader==shader){source.SetTexture("_RangeSun",shade);continue;}
            if(source.shader.name!="Universal Render Pipeline/Lit")continue;
            int mode=-1;string tint=null;
            bool pavement=r.bounds.size.y<.7f && r.bounds.size.x>2 && r.bounds.size.z>2;
            if(key=="City"){
                if(source.name=="Warm limestone"){
                    mode=pavement?0:1;tint=pavement?"9c9b94":"c7c4b6";
                    if(pavement && r.name.Contains("ground")){mode=2;tint="666f7d";}
                }
                if(source.name=="Asphalt"){mode=2;tint="595f68";}
            }
            if(key=="Construction" && (source.name=="Concrete" || (source.name=="Asphalt" && pavement))){
                mode=source.name=="Concrete"?3:2;
                tint=mode==3?"a4a3a0":"575e62";
            }
            if(key=="Desert" && source.name.StartsWith("Texture_FPSMap2"))mode=4;
            if(mode<0)continue;
            var id=key+" "+source.name+" "+mode;
            if(!materials.TryGetValue(id,out var mat)){
                mat=Make(id,shader);
                mat.SetTexture("_BaseMap",source.GetTexture("_BaseMap"));
                mat.SetTextureScale("_BaseMap",source.GetTextureScale("_BaseMap"));
                mat.SetTextureOffset("_BaseMap",source.GetTextureOffset("_BaseMap"));
                var col=source.GetColor("_BaseColor");
                if(tint!=null)ColorUtility.TryParseHtmlString("#"+tint,out col);
                mat.SetColor("_BaseColor",col);mat.SetFloat("_Style",mode);
                mat.SetTexture("_RangeSun",shade);
                materials.Add(id,mat);
            }
            r.sharedMaterial=mat;
        }
        Debug.Log($"REGION {key} finishes {materials.Count}");
    }
    public static void Run() => Apply(true);
    internal static void AuthorGround() => Apply(false);
    static void Apply(bool rebuild)
    {
        if(!Application.isBatchMode||Application.isPlaying)throw new InvalidOperationException();
        foreach(var key in Keys){
            string path=Root+"Prefabs/"+key+".prefab";
            var map=PrefabUtility.LoadPrefabContents(path);
            try{
                var art=new RegionAuthoring();
                if(rebuild)art.Install(key,Array.IndexOf(Keys,key),map);
                else
                {
                    var position=map.transform.position;
                    map.transform.position=Vector3.zero;
                    art.group=map.transform.Find("Regional skyline");
                    art.Skyline(key);
                    map.transform.position=position;
                }
                int tagged=0;
                foreach(var collider in map.GetComponentsInChildren<Collider>(true))
                {
                    if(collider.isTrigger)continue;
                    string id=collider.name.ToLowerInvariant();
                    FootstepSurfaceKind kind;
                    if(key=="Desert" && (id.StartsWith("b.floor.") || id.StartsWith("a.floor.")))kind=FootstepSurfaceKind.Sand;
                    else if(id.Contains("scaffolding")||id.Contains("steelplate")||id.Contains("grating"))kind=FootstepSurfaceKind.Metal;
                    else if(id.Contains("pallet")||id.Contains("plank"))kind=FootstepSurfaceKind.Wood;
                    else if(id.Contains("grass"))kind=FootstepSurfaceKind.Grass;
                    else continue;
                    if(!collider.TryGetComponent<FootstepSurface>(out var surface))
                        surface=collider.gameObject.AddComponent<FootstepSurface>();
                    surface.kind=kind;
                    tagged++;
                }
                Debug.Log($"STEP {key} tagged {tagged}");
                PrefabUtility.SaveAsPrefabAsset(map,path,out bool ok);
                if(!ok)throw new Exception(path);
            }finally{PrefabUtility.UnloadPrefabContents(map);}
        }
        AssetDatabase.SaveAssets();
        Debug.Log("REGION COMPLETE");
    }
}
#endif
