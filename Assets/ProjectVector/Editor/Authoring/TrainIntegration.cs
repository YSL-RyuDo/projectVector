#if UNITY_EDITOR
using System;
using System.Linq;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public static class TrainIntegration
{
    const string Target="Assets/ProjectVector/Shared/Maps/Prefabs/Train.prefab";
    static void Set(Object owner,string key,Object value)
    {
        var data=new SerializedObject(owner);
        data.FindProperty(key).objectReferenceValue=value;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void UpdateFinish()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException();
        var map=PrefabUtility.LoadPrefabContents(Target);
        try
        {
            DressFinish(map);
            if(!PrefabUtility.SaveAsPrefabAsset(map,Target))throw new IOException(Target);
        }
        finally{PrefabUtility.UnloadPrefabContents(map);}
    }

    static void DressFinish(GameObject map)
    {
        var hud=map.GetComponentInChildren<PayloadHudController>(true);
        var rects=map.GetComponentsInChildren<RectTransform>(true);
        RectTransform At(string key)=>rects.Single(r=>r.name==key);
        void Place(RectTransform rect,float x,float y,float width,float height)
        {
            rect.sizeDelta=new Vector2(width,height);
            rect.anchoredPosition=new Vector2(x,y);
        }
        TMP_Text Label(RectTransform rect,string value,float x,float y,int size,float width)
        {
            Place(rect,x,y,width,size*1.5f);
            var label=rect.GetComponent<TMP_Text>();
            label.text=value;
            label.color=Color.white;
            label.enableAutoSizing=false;
            label.fontSize=size;
            label.fontStyle=FontStyles.Normal;
            label.alignment=TextAlignmentOptions.Center;
            label.overflowMode=TextOverflowModes.Overflow;
            label.textWrappingMode=TextWrappingModes.NoWrap;
            label.raycastTarget=false;
            return label;
        }
        var card=At("ResultCard");
        card.anchorMin=card.anchorMax=new Vector2(.5f,.735f);
        Place(card,0,0,1200,240);
        At("ResultPlate").gameObject.SetActive(false);
        At("ResultAccent").gameObject.SetActive(false);
        At("BackdropVeil").GetComponent<Image>().color=new Color32(9,20,34,46);
        var group=card.GetComponent<CanvasGroup>();
        if(!group)group=card.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts=false;
        var signal=card.GetComponent<FreightFinishGraphic>();
        if(!signal)signal=card.gameObject.AddComponent<FreightFinishGraphic>();
        signal.group=group;
        signal.raycastTarget=false;
        Label(At("ResultTitle"),"A팀 승리",0,9,68,350);
        Label(At("ResultReason"),"열차 호송    /    거리 판정",0,65,23,330);
        Label(At("ResultDetail"),"최대 호송률",0,-63,20,160);
        TMP_Text Record(string key,int side)
        {
            var rect=(RectTransform)card.Find(key);
            if(!rect)
            {
                rect=Object.Instantiate(At("ResultDetail"),card,false);
                rect.name=key;
            }
            var label=Label(rect,side<0?"A팀   100%":"100%   B팀",side*354,-63,26,166);
            label.alignment=side<0?TextAlignmentOptions.Right:TextAlignmentOptions.Left;
            return label;
        }
        signal.left=Record("Best A",-1);
        signal.right=Record("Best B",1);
        Set(hud,"finishGraphic",signal);
        Set(hud,"liveHud",At("InGameHUD").gameObject);
        Set(hud,"overtimeHint",Label(At("OvertimeHint"),"열차 경합 중",61,4,22,218));
        var gold=new Color32(255,204,95,255);
        Place(At("OvertimeBanner"),0,-233,384,68);
        Label(At("OvertimeTitle"),"연장전",-117,4,25,132).color=gold;
        var bar=At("OvertimeTimerBar");
        bar.pivot=new Vector2(0,.5f);
        Place(bar,-150,-22,300,6);
        bar.GetComponent<Graphic>().color=gold;
    }

    static void Setup(GameObject map)
    {
        if(!map.GetComponent<RoundManager>())map.AddComponent<RoundManager>();
        var hud=map.GetComponentsInChildren<RectTransform>(true);
        foreach(var rect in hud)
        {
            if(rect.name is "TeamABanner" or "TeamBBanner" or "PrepCountdownPanel")
                rect.gameObject.SetActive(false);
        }
    }

    static void FormatButtons(RoomRulesPanelUI rules)
    {
        var source=new SerializedObject(rules);
        var names=new[]{"testMap","desert","construction","city","train"};
        var labels=new[]{"테스트맵","사막","공사장","도시","열차 호송"};
        for(int i=0;i<names.Length;i++)
        {
            var button=(Button)source.FindProperty(names[i]+"Button").objectReferenceValue;
            var label=button.GetComponentInChildren<TMP_Text>(true);
            label.text=labels[i];
            label.enableAutoSizing=false;
            label.fontSize=27;
            label.alignment=TextAlignmentOptions.Center;
        }
    }

    static void SetUpFreight(GameObject map, string output)
    {
        var info=map.GetComponent<MapInfo>();
        info.barriers=new GameObject("Departure gates");
        info.barriers.transform.SetParent(map.transform,false);
        var glass=AssetDatabase.LoadAssetAtPath<Material>("Assets/ThirdParty/FPS_Bundle/FPS_Map3/Materials/LowPolyFPS4_GLASS.mat");
        void Gate(string name,float x,float z)
        {
            var gate=GameObject.CreatePrimitive(PrimitiveType.Cube);
            gate.name=name;
            gate.transform.SetParent(info.barriers.transform,false);
            gate.transform.position=new Vector3(x,2.6f,z);
            gate.transform.localScale=new Vector3(8.55f,5.2f,.16f);
            gate.GetComponent<MeshRenderer>().sharedMaterial=glass;
        }
        Gate("A",173.8f,181);
        Gate("B north",126.2f,121);
        Gate("B south",126.2f,107.5f);
        for(int i=0;i<3;i++)
        {
            info.attackSpawnPoints[i].rotation=Quaternion.Euler(0,180,0);
            info.defendSpawnPoints[i].rotation=Quaternion.Euler(0,i==0?180:0,0);
        }
        var nodes=map.GetComponentsInChildren<Transform>(true);
        var header=new StringBuilder("// Generated by TrainIntegration.Install. Base, A1, A2, B1, B2.\n#pragma once\nnamespace Train {\nstruct Spawn {float x,z,yaw;};\ninline constexpr Spawn stations[5][2][3]={\n");
        foreach(var stage in new[]{"Base","A-1","A-2","B-1","B-2"})
        {
            header.AppendLine("{");
            foreach(string side in new[]{"A","B"})
            {
                string group=side=="B" && stage=="A-2"?"A-1":side=="B" && stage=="B-2"?"B point":stage;
                header.Append("{");
                for(int i=1;i<=3;++i)
                {
                    var t=nodes.Single(n=>n.name==$"Spawn {group} ({side}{i})");
                    header.Append(FormattableString.Invariant($"{{{t.position.x:F6}f,{t.position.z:F6}f,{t.eulerAngles.y:F4}f}},"));
                }
                header.AppendLine("},");
            }
            header.AppendLine("},");
        }
        header.AppendLine("};\nstruct Pickup {float x,z;bool speed;};\ninline constexpr Pickup pickups[]={");
        var items=map.GetComponentsInChildren<UsableItem>(true).OrderBy(i=>i.name,StringComparer.Ordinal).ToArray();
        if(items.Length==0||items.Length>32)throw new Exception("Invalid Train pickup count");
        var hud=map.GetComponentInChildren<PayloadHudController>(true);
        hud.pickups=items.Select(i=>i.gameObject).ToArray();
        foreach(var item in items)
        {
            var p=item.transform.position;
            var speed=item is MovementSpeedItem?"true":"false";
            header.AppendLine(FormattableString.Invariant($"{{{p.x:F5}f,{p.z:F5}f,{speed}}},"));
            foreach(var trigger in item.GetComponentsInChildren<Collider>())trigger.enabled=false;
            Object.DestroyImmediate(item);
        }
        header.AppendLine("};\n}");
        File.WriteAllText(Path.Combine(output,"TrainStations.generated.h"),header.ToString().Replace("\r\n","\n"));
        var rects=map.GetComponentsInChildren<RectTransform>(true);
        RectTransform At(string key)=>rects.Single(r=>r.name==key);
        foreach(var pair in new[]{("TeamAFill",new Color32(47,171,255,255)),("TeamBFill",new Color32(249,72,91,255))})
            At(pair.Item1).GetComponent<Image>().color=pair.Item2;
        At("TrainRuleHint").GetComponent<TMP_Text>().text="열차에 접근해 상대 거점까지 호송";
        At("TeamALabel").GetComponent<TMP_Text>().text="A팀 호송";
        At("TeamBLabel").GetComponent<TMP_Text>().text="B팀 호송";
        var marker=At("TrainMarker");
        marker.sizeDelta=new Vector2(44,34);
        marker.GetComponent<Image>().color=new Color32(16,28,39,255);
        void Shape(string name,int x,int y,int width,int height)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Image));
            var r=(RectTransform)go.transform;
            r.SetParent(marker,false);r.sizeDelta=new Vector2(width,height);r.anchoredPosition=new Vector2(x,y);
            var img=go.GetComponent<Image>();img.raycastTarget=false;img.color=new Color32(255,222,135,255);
        }
        Shape("Car",0,-1,30,10);Shape("Cab",-7,7,13,6);Shape("Stack",9,6,5,4);
        Shape("Wheel L",-9,-10,6,5);Shape("Wheel R",9,-10,6,5);
        At("PrepCountdownPanel").gameObject.SetActive(false);
        var countdown=At("PrepCountdownText").GetComponent<TMP_Text>();
        countdown.overflowMode=TextOverflowModes.Overflow;
        countdown.fontSize=38;
        At("PrepTitle").GetComponent<TMP_Text>().text="출발 준비";
        At("PrepSubText").GetComponent<TMP_Text>().text="준비가 끝나면 스폰 문이 열립니다";
    }

    // Use only the visible meshes near the train for the pick scene. No network
    // objects, collision, gameplay scripts or second live train in the preview.
    public static void InstallPresentation()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException();
        const string path="Assets/ProjectVector/Shared/Maps/Prefabs/TrainPickStage.prefab";
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var map=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Target));
        var train=map.GetComponentInChildren<PayloadTrainController>();
        // Evaluate the authored initial formation before sampling renderer positions.
        typeof(PayloadTrainController).GetMethod("Start",System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).Invoke(train,null);
        var focus=train.LocomotiveA.position;
        var stage=new GameObject("TrainPickStage");
        var look=Quaternion.LookRotation(new Vector3(-1,0,-1));
        var origin=focus-look*Vector3.forward*8;
        origin.y=0;
        var inverse=Quaternion.Inverse(look);
        foreach(var mesh in map.GetComponentsInChildren<MeshRenderer>())
        {
            var filter=mesh.GetComponent<MeshFilter>();
            if(!filter || !filter.sharedMesh || !mesh.enabled || mesh.bounds.SqrDistance(focus)>45*45)continue;
            var piece=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
            // The approach fence crosses the pick camera at ground level.
            // Keep this change confined to the preview; the playable map is untouched.
            piece.layer=31;
            if(mesh.name.StartsWith("Fence_01",StringComparison.Ordinal) &&
                (mesh.transform.position-origin).sqrMagnitude<12*12)piece.SetActive(false);
            piece.transform.SetParent(stage.transform,false);
            piece.transform.localPosition=inverse*(mesh.transform.position-origin);
            piece.transform.localRotation=inverse*mesh.transform.rotation;
            piece.transform.localScale=mesh.transform.lossyScale;
            piece.GetComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
            piece.GetComponent<MeshRenderer>().sharedMaterials=mesh.sharedMaterials;
        }
        var target=inverse*(focus-origin);
        for(int i=0;i<2;i++)
        {
            var pose=new GameObject(i==0?"TrainIntroStart":"TrainIntroEnd").transform;
            pose.SetParent(stage.transform,false);
            pose.localPosition=target+inverse*(i==0?new Vector3(19,15,16):new Vector3(11,8,12));
            pose.localRotation=Quaternion.LookRotation(target-pose.localPosition);
        }
        var prefab=PrefabUtility.SaveAsPrefabAsset(stage,path);
        FreightArt.ResultStage(prefab,focus,look);
        var scene=EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Match/Scenes/Game_TestVersion.unity");
        T Get<T>() where T:Component=>Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
        var labels=Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        TMP_Text Label(string key)=>labels.Single(t=>t.name==key);
        var load=Get<MatchLoadingPresentation>();
        load.teamALabel=Label("AttackLabel");
        load.teamBLabel=Label("DefenceLabel");
        var pick=Get<PickSelectionPresentation>();
        pick.objective=Label("GameRoundDescriptionText");
        var obs=Get<ObserverView>();
        Array.Resize(ref obs.maps,5);
        obs.maps[4]=load.train;
        var backdrop=Get<PickMapBackdrop>();
        var intro=Get<MapIntroPresentation>();
        Array.Resize(ref backdrop.maps,5);
        Array.Resize(ref intro.startPoses,5);
        Array.Resize(ref intro.endPoses,5);
        var preview=backdrop.maps[4];
        if(!preview)preview=(GameObject)PrefabUtility.InstantiatePrefab(prefab,backdrop.stageRoot.transform);
        preview.transform.position=((Transform)new SerializedObject(Get<PickManager>()).FindProperty("previewSpawnPoint").objectReferenceValue).position;
        preview.SetActive(false);
        backdrop.maps[4]=preview;
        intro.startPoses[4]=preview.transform.Find("TrainIntroStart");
        intro.endPoses[4]=preview.transform.Find("TrainIntroEnd");
        foreach(var obj in new Object[]{load,pick,obs,backdrop,intro})EditorUtility.SetDirty(obj);
        EditorSceneManager.SaveScene(scene);
    }

    public static void InstallQueue()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException();
        var scene=EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Lobby/Scenes/Lobby.unity");
        var menu=Object.FindFirstObjectByType<NormalModeMenu>(FindObjectsInactive.Include);
        if(!menu.trainButton)
        {
            var row=Object.Instantiate(menu.demolitionButton,menu.panel.transform);
            row.name="Train";
            row.onClick=new Button.ButtonClickedEvent();
            var pos=(RectTransform)row.transform;
            var delta=pos.anchoredPosition-((RectTransform)menu.deathmatchButton.transform).anchoredPosition;
            pos.anchoredPosition+=delta;
            ((RectTransform)menu.panel.transform).sizeDelta+=Vector2.up*Mathf.Abs(delta.y);
            row.transform.Find("Title").GetComponent<TMP_Text>().text="열차 호송";
            row.transform.Find("ModeType/Text").GetComponent<TMP_Text>().text="호송";
            row.transform.Find("ModeType").GetComponent<Image>().color=new Color(.12f,.46f,.44f);
            menu.trainButton=row;
            menu.trainCheck=row.transform.Find("SelectedCheck").gameObject;
            menu.trainBackground=row.GetComponent<Image>();
            menu.Select(false);
            EditorUtility.SetDirty(menu);
        }
        FormatButtons(Object.FindFirstObjectByType<RoomRulesPanelUI>(FindObjectsInactive.Include));
        EditorSceneManager.SaveScene(scene);
        scene=EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Match/Scenes/Game_TestVersion.unity");
        var loading=Object.FindFirstObjectByType<MatchLoadingPresentation>(FindObjectsInactive.Include);
        Set(loading,"train",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ProjectVector/Shared/Maps/Art/TrainLoading.png"));
        EditorSceneManager.SaveScene(scene);
    }

    public static void Install()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException();
        var scene=EditorSceneManager.OpenScene("Assets/ThirdParty/Map_Test.unity");
        var roots=scene.GetRootGameObjects();
        var train=Object.FindFirstObjectByType<PayloadTrainController>();
        var path=train.GetComponent<TrainPath>();
        path.BuildPath();
        // Map_Test uses an unnamed layer (27) excluded by gameplay cameras.
        // Use the ordinary world layer for both models and collision.
        void WorldLayer(Transform car)
        {
            foreach(var node in car.GetComponentsInChildren<Transform>(true))node.gameObject.layer=0;
        }
        WorldLayer(train.LocomotiveA);
        WorldLayer(train.LocomotiveB);
        var cars=new SerializedObject(train).FindProperty("cargoCars");
        for(int i=0;i<cars.arraySize;i++)WorldLayer((Transform)cars.GetArrayElementAtIndex(i).objectReferenceValue);
        var map=new GameObject("Train");
        // Keep team artwork and item transforms. Only the server awards pickups.
        foreach(var root in roots)
        {
            if(root.name is "Controller" or "Teams" or "PostProcessing" or "Directional Light")continue;
            root.transform.SetParent(map.transform,true);
        }
        if(map.GetComponentInChildren<PlayerIdentity>(true))throw new Exception("Unexpected test actor");
        var info=map.AddComponent<MapInfo>();
        var markers=map.GetComponentsInChildren<Transform>(true);
        Transform[] Spawns(string team) => Enumerable.Range(1,3)
            .Select(i=>markers.Single(x=>x.name==$"Spawn Base ({team}{i})")).ToArray();
        info.attackSpawnPoints=Spawns("A");
        info.defendSpawnPoints=Spawns("B");
        var center=new GameObject("TrainCenter").transform;
        center.SetParent(map.transform);
        center.position=path.GetPosition(path.TotalLength*.5f);
        var refs=map.AddComponent<MiniMapWorldReferences>();
        Set(refs,"zoneAPosition",path.Points.Last());
        Set(refs,"zoneBPosition",path.Points.First());
        Set(refs,"fullMapCenter",center);
        var settings=new SerializedObject(refs);
        settings.FindProperty("fullMapSize").floatValue=240;
        settings.FindProperty("fullMapHeight").floatValue=300;
        settings.FindProperty("hudSize").floatValue=28;
        settings.ApplyModifiedPropertiesWithoutUndo();
        Set(info,"matchSky",AssetDatabase.LoadAssetAtPath<Material>("Assets/ProjectVector/Shared/Maps/Art/Regions/City Sky.mat"));
        if(!map.GetComponentInChildren<PayloadHudController>(true))throw new Exception("Missing HUD");
        foreach(var canvas in map.GetComponentsInChildren<Canvas>(true))canvas.sortingOrder=-1;
        var export=new StringBuilder("// Generated by TrainIntegration.Install (Map_Test, B to A).\n#pragma once\nnamespace Train {\nstruct Point { float x,z; };\ninline constexpr Point rail[]={\n");
        foreach(var t in path.Points)
            export.AppendLine(FormattableString.Invariant($"{{{t.position.x:F6}f,{t.position.z:F6}f}},"));
        export.AppendLine("};\ninline constexpr Point spawn[2][3]={");
        foreach(var team in new[]{info.attackSpawnPoints,info.defendSpawnPoints})
        {
            export.Append("{");
            foreach(var t in team)export.Append(FormattableString.Invariant($"{{{t.position.x:F6}f,{t.position.z:F6}f}},"));
            export.AppendLine("},");
        }
        export.AppendLine("};\n}");
        var args=Environment.GetCommandLineArgs();
        string output=args[Array.IndexOf(args,"-viewBuildDir")+1];
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output,"TrainRoute.generated.h"),export.ToString().Replace("\r\n","\n"));
        Setup(map);
        SetUpFreight(map,output);
        DressFinish(map);
        FreightArt.Dress(map);
        var prefab=PrefabUtility.SaveAsPrefabAsset(map,Target);
        if(!prefab)throw new Exception("Could not bake train");
        scene=EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Match/Scenes/Game_TestVersion.unity");
        var match=new SerializedObject(Object.FindFirstObjectByType<MatchManager>(FindObjectsInactive.Include));
        var maps=match.FindProperty("maps");
        if(!Enumerable.Range(0,maps.arraySize).Any(i=>maps.GetArrayElementAtIndex(i).objectReferenceValue==prefab))
        {
            maps.arraySize++;
            maps.GetArrayElementAtIndex(maps.arraySize-1).objectReferenceValue=prefab;
            match.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);
        }
        scene=EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Lobby/Scenes/Lobby.unity");
        var rules=Object.FindFirstObjectByType<RoomRulesPanelUI>(FindObjectsInactive.Include);
        var serialized=new SerializedObject(rules);
        if(!serialized.FindProperty("trainButton").objectReferenceValue)
        {
            var buttons=new[]{"testMap","desert","construction","city"}.Select(k=>
                (Button)serialized.FindProperty(k+"Button").objectReferenceValue).ToList();
            var city=buttons.Last();
            var rail=Object.Instantiate(city,city.transform.parent);
            rail.name="TrainMapButton";
            rail.onClick=new Button.ButtonClickedEvent();
            foreach(var label in rail.GetComponentsInChildren<TMP_Text>(true)) label.text="열차 밀기";
            buttons.Add(rail);
            int axis=Mathf.Abs(city.transform.localPosition.x-buttons[0].transform.localPosition.x)>1?0:1;
            var rects=buttons.Select(b=>(RectTransform)b.transform).ToArray();
            float step=rects[1].anchoredPosition[axis]-rects[0].anchoredPosition[axis];
            float width=rects[0].sizeDelta[axis];
            float size=(width*4-8)/5;
            float start=rects[0].anchoredPosition[axis]+Mathf.Sign(step)*(size-width)/2;
            for(int i=0;i<5;i++)
            {
                var pos=rects[i].anchoredPosition;
                var extent=rects[i].sizeDelta;
                extent[axis]=size; pos[axis]=start+i*Mathf.Sign(step)*(size+8);
                rects[i].sizeDelta=extent;rects[i].anchoredPosition=pos;
            }
            Set(rules,"trainButton",rail);
            FormatButtons(rules);
            rules.ApplySelectedMap("TestMap");
            EditorSceneManager.SaveScene(scene);
        }
        TacticalPlanAuthoring.BakeTrain();
        ScannerOcclusionExport.Run();
        Debug.Log("TRAIN installed");
    }
}
#endif
