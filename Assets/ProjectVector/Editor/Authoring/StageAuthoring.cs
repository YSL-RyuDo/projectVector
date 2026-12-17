#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static partial class StageAuthoring
{
    const string Root="Assets/ProjectVector/";
    static readonly Color Panel=new(.039f,.063f,.094f,.94f), Ice=new(.34f,.89f,1);
    static T Ensure<T>(Component parent) where T:Component =>
        parent.TryGetComponent<T>(out var value) ? value : parent.gameObject.AddComponent<T>();
    static RectTransform Box(Transform parent,string name,float x,float y,float width,float height)
    {
        var t=parent.Find(name) as RectTransform;
        if(!t)
        {
            t=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            t.SetParent(parent,false);
            t.gameObject.layer=parent.gameObject.layer;
        }
        t.anchorMin=t.anchorMax=t.pivot=new Vector2(.5f,.5f);
        t.sizeDelta=new Vector2(width,height);
        t.anchoredPosition=new Vector2(x,y);
        return t;
    }
    static HudShapeGraphic Shape(RectTransform t,HudShapeGraphic.Shape kind,Color color)
    {
        var g=Ensure<HudShapeGraphic>(t);
        g.shape=kind;g.color=color;g.raycastTarget=false;
        return g;
    }
    static TMP_Text Text(RectTransform t,string value,int size,Color color)
    {
        var label=Ensure<TextMeshProUGUI>(t);
        label.text=value;label.fontSize=size;label.color=color;
        label.textWrappingMode=TextWrappingModes.NoWrap;
        label.alignment=TextAlignmentOptions.Center;
        label.raycastTarget=false;
        CombatHudAuthoring.ApplyHudType(label);
        label.fontStyle=FontStyles.Normal;
        return label;
    }
    static Button Action(RectTransform rect,string label)
    {
        var background=Ensure<Image>(rect);
        background.color=Color.white;
        var b=Ensure<Button>(rect);
        b.targetGraphic=background;
        var colors=b.colors;
        colors.normalColor=Panel;
        colors.highlightedColor=colors.selectedColor=new Color(.12f,.29f,.39f,1);
        colors.pressedColor=new Color(.07f,.15f,.22f,1);
        b.colors=colors;
        if(label!=null)Text(Box(rect,"Label",0,0,rect.sizeDelta.x,48),label,23,Color.white);
        return b;
    }
    static AudioClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>(Root+"Shared/Audio/Match/"+name+".wav")
        ?? throw new Exception("Missing sound "+name);
    static CanvasGroup Group(RectTransform rect)
    {
        var group=Ensure<CanvasGroup>(rect);
        group.interactable=group.blocksRaycasts=false;
        group.alpha=0;
        return group;
    }
    static void Combat()
    {
        var feedback=Object.FindFirstObjectByType<CombatFeedbackUI>(FindObjectsInactive.Include);
        var canvas=feedback.GetComponentInParent<Canvas>(true);
        var root=Box(canvas.transform,"Combat moments",0,0,0,0);
        var m=Ensure<CombatMoments>(root);
        var badge=Box(root,"Streak",0,-214,280,200);
        m.badge=Group(badge);
        Shape(Box(badge,"Plate",0,0,94,94),HudShapeGraphic.Shape.Diamond,Panel);
        m.ring=Shape(Box(badge,"Pulse",0,0,96,96),HudShapeGraphic.Shape.SegmentedArc,Ice);
        m.ring.thickness=4;m.ring.SetCharge(1,6);
        m.gem=Shape(Box(badge,"Rank",0,47,14,14),HudShapeGraphic.Shape.Diamond,Ice);
        m.count=Text(Box(badge,"Count",0,1,80,60),"1",36,Color.white);
        Shape(Box(badge,"Strip",0,-89,240,68),HudShapeGraphic.Shape.CutPanel,Panel);
        m.label=Text(Box(badge,"Title",0,-73,230,34),"처치",23,Color.white);
        m.caption=Text(Box(badge,"Line",0,-104,230,30),"",18,Ice);
        var bearing=Box(root,"Impact direction",0,0,0,0);
        m.bearing=Group(bearing);
        var red=new Color(1,.21f,.14f,.94f);
        foreach(int sign in new[]{-1,1})
        {
            var wing=Box(bearing,sign<0?"Left":"Right",sign*25,134,54,6);
            wing.localEulerAngles=new Vector3(0,0,-sign*13);
            var part=Ensure<Image>(wing);part.color=red;part.raycastTarget=false;
        }
        Shape(Box(bearing,"Tip",0,151,17,10),HudShapeGraphic.Shape.HeadingArrow,red);
        var notice=Box(root,"Last standing",0,246,370,49);
        m.notice=Group(notice);
        Shape(notice,HudShapeGraphic.Shape.CutPanel,Panel);
        m.callout=Text(Box(notice,"Callout",0,0,360,44),"",24,new Color(1,.81f,.4f));
        m.channel=Ensure<AudioSource>(root);
        m.channel.playOnAwake=false;
        m.chains=Enumerable.Range(1,6).Select(i=>Clip("Chain"+i)).ToArray();
        m.win=Clip("RoundWin");m.loss=Clip("RoundLoss");m.clutch=Clip("Clutch");m.ace=Clip("Ace");
        var world=GameObject.Find("Ability accents");
        if(!world)world=new GameObject("Ability accents");
        var colors=new[]{Ice,new Color(.71f,.47f,1),new Color(.32f,1,.61f),new Color(1,.57f,.16f)};
        m.skills=new ParticleSystem[4];
        for(int i=0;i<4;i++)
        {
            string key="Role "+i;
            var node=world.transform.Find(key);
            if(!node){node=new GameObject(key).transform;node.SetParent(world.transform,false);}
            var fx=m.skills[i]=Ensure<ParticleSystem>(node);
            fx.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=fx.main;
            main.playOnAwake=main.loop=false;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=96;main.startColor=colors[i];
            main.startSpeed=new ParticleSystem.MinMaxCurve(1.3f,i==3?7:4);
            main.startLifetime=new ParticleSystem.MinMaxCurve(.15f,i==1?.55f:.32f);
            main.startSize=new ParticleSystem.MinMaxCurve(.045f,.115f);
            var emission=fx.emission;emission.enabled=false;
            var shape=fx.shape;shape.enabled=true;
            shape.shapeType=new[]{ParticleSystemShapeType.Circle,ParticleSystemShapeType.Sphere,ParticleSystemShapeType.Cone,ParticleSystemShapeType.Hemisphere}[i];
            shape.radius=i==1?.58f:.17f;shape.rotation=new Vector3(-90,0,0);
            var size=fx.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,0));
            var renderer=fx.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=ShowcaseAuthoring.SkillMaterial();
            if(!renderer.sharedMaterial)throw new Exception("Missing accent material");
        }
        EditorUtility.SetDirty(m);
    }
    static Sprite Portrait(GameObject prefab,string key,Color tint)
    {
        string path=Root+"Modules/Lobby/Preview/"+key+"Roster.png";
        var model=Object.Instantiate(prefab,new Vector3(0,0,-400),Quaternion.Euler(0,164,0));
        var camera=new GameObject("Portrait camera").AddComponent<Camera>();
        var rt=RenderTexture.GetTemporary(600,600,24);
        var old=RenderTexture.active;
        var tex=new Texture2D(600,600,TextureFormat.RGB24,false);
        try
        {
            var animator=model.GetComponentInChildren<Animator>();
            if(animator && animator.runtimeAnimatorController)
            {
                animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                animator.Update(0);animator.Update(.15f);
            }
            foreach(var item in model.GetComponentsInChildren<Transform>(true))item.gameObject.layer=13;
            var bounds=model.GetComponentsInChildren<SkinnedMeshRenderer>().Select(x=>x.bounds)
                .Aggregate((a,b)=>{a.Encapsulate(b);return a;});
            var head=animator && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            var focus=head ? head.position : bounds.center+Vector3.up*bounds.size.y*.35f;
            float height=head?Mathf.Abs(head.position.y-model.transform.position.y):bounds.size.y*.85f;
            Debug.Log("PORTRAIT "+key+" head="+focus+" height="+height+" bounds="+bounds);
            camera.transform.position=focus+Vector3.back*5-Vector3.up*height*(key=="Duelist"?.015f:.098f);
            camera.orthographic=true;
            camera.orthographicSize=height*(key=="Duelist"?.41f:.355f);
            camera.cullingMask=1<<13;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Color.Lerp(Panel,tint,.27f);
            camera.targetTexture=rt;
            camera.Render();
            RenderTexture.active=rt;
            tex.ReadPixels(new Rect(0,0,600,600),0,0);
            tex.Apply();
            System.IO.File.WriteAllBytes(path,tex.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture=null;RenderTexture.active=old;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tex);Object.DestroyImmediate(camera.gameObject);Object.DestroyImmediate(model);
        }
        AssetDatabase.ImportAsset(path);
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType=TextureImporterType.Sprite;importer.spriteImportMode=SpriteImportMode.Single;
        importer.mipmapEnabled=true;importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
    static void Lobby()
    {
        var c=Object.FindFirstObjectByType<CharacterPanelController>(FindObjectsInactive.Include);
        var data=new SerializedObject(c);
        var panel=(GameObject)data.FindProperty("characterPanel").objectReferenceValue;
        var detail=panel.transform.Find("Select Panel");
        data.FindProperty("detail").objectReferenceValue=detail.gameObject;
        var characters=data.FindProperty("characters");
        var cam=c.ObjectSpawnPoint.parent.GetComponentInChildren<Camera>(true);
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.clear;
        EditorUtility.SetDirty(cam);
        var keys=new[]{"Initiator","Controller","Sentinel","Duelist"};
        var colors=new[]{Ice,new Color(.77f,.64f,1),new Color(.43f,1,.76f),new Color(1,.64f,.4f)};
        for(int i=0;i<4;i++)
        {
            var character=characters.GetArrayElementAtIndex(i);
            Portrait((GameObject)character.FindPropertyRelative("characterPrefab").objectReferenceValue,keys[i],colors[i]);
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(c);
    }
    static void Results()
    {
        var s=Object.FindFirstObjectByType<ResultVictorySequence>(FindObjectsInactive.Include);
        var parent=s.replay.transform.parent;
        s.routeButton=Action(Box(parent,"Open trail",395,474,265,61),"처치 동선");
        s.routeButton.gameObject.SetActive(false);
        var plan=Box(parent,"Tactical trail",0,0,660,660);
        s.routePlan=Ensure<RawImage>(plan);
        s.route=Ensure<RouteHighlight>(Box(plan,"Route",0,0,660,660));
        s.route.raycastTarget=false;
        var bar=Box(plan,"Header",0,362,660,64);
        Shape(bar,HudShapeGraphic.Shape.CutPanel,Panel);
        s.routeLabel=Text(Box(bar,"Title",-78,0,470,50),"나의 처치 기록",24,Color.white);
        s.closeRoute=Action(Box(bar,"Close",254,0,126,49),"닫기");
        plan.gameObject.SetActive(false);
        s.award=Ensure<AudioSource>(Box(s.transform,"Award sound",0,0,0,0));
        s.award.playOnAwake=false;s.award.clip=Clip("Star");s.award.volume=.52f;
        EditorUtility.SetDirty(s);
    }
    static void Save(string path,System.Action build)
    {
        var scene=EditorSceneManager.OpenScene(Root+"Modules/"+path+".unity");
        build();
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Unable to save "+path);
        Debug.Log("STAGE saved "+path);
    }
    public static void Run()
    {
        if(!Application.isBatchMode)throw new Exception("Batch only");
        RegionAuthoring.AuthorGround();
        Save("Match/Scenes/Game_TestVersion",Combat);
        Save("Lobby/Scenes/Lobby",Lobby);
        Save("Results/Scenes/Result",Results);
        FootstepMotionVerification.AuthorAndRun();
        Debug.Log("STAGE ready");
    }
}
#endif
