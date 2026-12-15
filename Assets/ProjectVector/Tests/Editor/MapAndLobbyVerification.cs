#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class MapAndLobbyVerification
{
    const string Root="Assets/ProjectVector/";
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly string Output=Path.Combine(Path.GetTempPath(),"VectorShowcaseChecks");

    static T Field<T>(object o,string key) => (T)o.GetType().GetField(key,Private).GetValue(o);
    static object Invoke(object o,string method) => o.GetType().GetMethod(method,Private).Invoke(o,null);
    static void Check(bool ok,string error) { if(!ok) throw new InvalidOperationException(error); }
    public static void Run()
    {
        if(!Application.isBatchMode || Application.isPlaying) throw new InvalidOperationException("Batch verification only");
        Directory.CreateDirectory(Output);
        Maps();
        Lobby();
        Debug.Log("PREVIEW checks passed");
    }

    static void Maps()
    {
        EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        var manager=Object.FindFirstObjectByType<MiniMapManager>(FindObjectsInactive.Include);
        var projection=Field<RectTransform>(manager,"_overlayMarkerContainer").GetComponent<TacticalMapProjection>();
        var hud=Field<RectTransform>(manager,"_hudMarkerContainer").GetComponent<TacticalMapProjection>();
        var hudImage=hud.GetComponent<RawImage>();
        var controller=Field<MiniMapCamera>(projection,"mapCamera");
        var image=projection.GetComponent<RawImage>();
        var original=image.texture;
        MiniMapCamera.Instance=null;
        MiniMapManager.Instance=null;
        Invoke(controller,"Awake");
        Invoke(manager,"Awake");
        Invoke(manager,"Start");
        Invoke(projection,"Awake");
        Invoke(hud,"Awake");
        var cam=controller.Camera;
        var display=new GameObject("Plan inspection").AddComponent<Camera>();
        display.transform.position=Vector3.up*500;
        display.clearFlags=CameraClearFlags.SolidColor;
        display.backgroundColor=Color.black;
        display.cullingMask=LayerMask.GetMask("UI");
        display.farClipPlane=5;
        var canvas=projection.GetComponentInParent<Canvas>(true);
        foreach(var key in new[]{"TestMap","City","Desert","Construction"})
        {
            var map=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"Shared/Maps/Prefabs/"+key+".prefab"),Vector3.zero,Quaternion.identity);
            var refs=map.GetComponentInChildren<MiniMapWorldReferences>(true);
            Check(!((IEnumerator)Invoke(refs,"Start")).MoveNext(),"Missing map managers");
            var plan=controller.TacticalPlan;
            Check(plan && plan.name==key && plan.wrapMode==TextureWrapMode.Clamp,"Plan missing "+key);
            var center=Field<Transform>(refs,"fullMapCenter").position;
            var spawn=map.GetComponent<MapInfo>().attackSpawnPoints[0];
            controller.SetTarget(spawn);
            manager.ShowOverlayMiniMap();
            projection.GetComponentInParent<SmokeTargetingView>().ResetSelection();
            Check(projection.isActiveAndEnabled,"Inactive overlay");
            foreach(int rotation in new[]{0,1,37,135})
            {
                if(rotation<2) controller.SetLocalRoundRole((byte)rotation);
                else controller.SetSmokeHeading(rotation);
                Invoke(projection,"Refresh");
                Invoke(manager,"UpdateZoneMarkerPositions");
                Check(image.texture==plan,"Incorrect texture");
                using(var mesh=new VertexHelper())
                {
                    mesh.AddVert(Vector3.zero,Color.white,Vector2.zero);
                    mesh.AddVert(Vector3.zero,Color.white,Vector2.right);
                    mesh.AddVert(Vector3.zero,Color.white,Vector2.up);
                    projection.ModifyMesh(mesh);
                    Vector2 UV(int i) { var v=new UIVertex(); mesh.PopulateUIVertex(ref v,i); return v.uv0; }
                    foreach(var point in new[]{spawn,Field<Transform>(refs,"zoneAPosition"),Field<Transform>(refs,"zoneBPosition")})
                    {
                        var p=cam.WorldToViewportPoint(point.position);
                        var uv=UV(0)+(UV(1)-UV(0))*p.x+(UV(2)-UV(0))*p.y;
                        var delta=point.position-center;
                        var expected=Vector2.one*.5f+new Vector2(delta.x,delta.z)/(2*controller.PlanRadius);
                        Check(Vector2.Distance(uv,expected)<.0001f,"Misaligned "+key+" "+rotation);
                    }
                }
                if(rotation==0) Capture(canvas,display,key+"-overlay");
            }
            manager.SetStoreSuppressed(true);
            Check(!projection.gameObject.activeInHierarchy,"Store hides map");
            manager.SetStoreSuppressed(false);
            Check(projection.gameObject.activeInHierarchy && controller.IsOverlayMode,"Store restores map");
            manager.ShowHUDMiniMap();
            Invoke(projection,"Refresh");
            Check(image.texture==original && !controller.IsOverlayMode,"HUD restore");
            foreach(var target in new[]{spawn,Field<Transform>(refs,"zoneAPosition"),Field<Transform>(refs,"zoneBPosition")})
            {
                controller.SetTarget(target);
                Invoke(controller,"LateUpdate");
                Invoke(hud,"Refresh");
                Check(hudImage.texture==plan,"HUD missing "+key);
                using(var mesh=new VertexHelper())
                {
                    var testPoint=target.position+new Vector3(4,0,-2);
                    var viewport=cam.WorldToViewportPoint(testPoint);
                    mesh.AddVert(Vector3.zero,Color.white,new Vector2(viewport.x,viewport.y));
                    hud.ModifyMesh(mesh);
                    var v=new UIVertex();
                    mesh.PopulateUIVertex(ref v,0);
                    var delta=testPoint-center;
                    var expected=Vector2.one*.5f+new Vector2(delta.x,delta.z)/(2*controller.PlanRadius);
                    Check(Vector2.Distance(v.uv0,expected)<.0001f,"HUD tracking "+key);
                }
            }
            controller.SetMapFraming(30,70,50,100);
            Invoke(hud,"Refresh");
            Check(hudImage.texture==original,"HUD fallback "+key);
            manager.ShowOverlayMiniMap();
            Invoke(projection,"Refresh");
            Check(image.texture==original,"Missing plan must restore the original map");
            manager.ShowHUDMiniMap();
            Object.DestroyImmediate(map);
            Debug.Log("PREVIEW "+key+" team and rotated projection OK");
        }
    }

    public static void BakeLobbyThumbnails()
    {
        if(!Application.isBatchMode || Application.isPlaying) throw new InvalidOperationException("Offline only");
        EditorSceneManager.OpenScene(Root+"Modules/Lobby/Scenes/Lobby.unity");
        var panel=Object.FindFirstObjectByType<LobbyPanelController>(FindObjectsInactive.Include);
        var cam=Field<Camera>(panel,"lobbyCamera");
        cam.cullingMask&=~LayerMask.GetMask("UI");
        var dir=Root+"Modules/Lobby/UI/Backgrounds";
        if(!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Root+"Modules/Lobby/UI","Backgrounds");
        var rt=RenderTexture.GetTemporary(256,144,24);
        var pic=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        var previous=RenderTexture.active;
        var original=cam.targetTexture;
        try
        {
            cam.targetTexture=rt;
            for(int i=0;i<Field<LobbyBackgroundPreset[]>(panel,"backgroundPresets").Length;i++)
            {
                panel.ApplyBackgroundPreset(i);
                cam.Render();
                RenderTexture.active=rt;
                pic.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                pic.Apply();
                var path=dir+"/LobbyView"+i+".png";
                File.WriteAllBytes(path,pic.EncodeToPNG());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType=TextureImporterType.Sprite;
                importer.spriteImportMode=SpriteImportMode.Single;
                importer.mipmapEnabled=true;
                importer.wrapMode=TextureWrapMode.Clamp;
                importer.SaveAndReimport();
                var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if(!sprite) throw new Exception("Missing thumbnail "+i);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out string guid,out long id);
                Debug.Log($"PREVIEW LobbyView{i} {guid} {id}");
            }
        }
        finally
        {
            cam.targetTexture=original;
            RenderTexture.active=previous;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(pic);
        }
    }

    static void Lobby()
    {
        EditorSceneManager.OpenScene(Root+"Modules/Lobby/Scenes/Lobby.unity");
        var panel=Object.FindFirstObjectByType<LobbyPanelController>(FindObjectsInactive.Include);
        Check(NetworkManager.Instance==null,"Offline lobby check only");
        Invoke(panel,"Start");
        var background=Field<GameObject>(panel,"backgroundSelectPopup");
        var character=Field<GameObject>(panel,"characterSelectPopup");
        var cam=Field<Camera>(panel,"lobbyCamera");
        var canvas=panel.GetComponent<Canvas>();
        var lobby=background.transform.parent;
        lobby.gameObject.SetActive(true);
        foreach(Transform child in canvas.transform)
            if(child!=lobby) child.gameObject.SetActive(false);
        panel.ApplyCharacter(0);
        panel.ApplyBackgroundPreset(0);
        var model=Field<GameObject>(panel,"currentCharacter");
        foreach(var animator in model.GetComponentsInChildren<Animator>())
            if(animator.runtimeAnimatorController)
            {
                animator.Rebind();
                animator.Update(.5f);
            }
        panel.OnClickOpenBackgroundSelect();
        Check(background.activeInHierarchy && !character.activeSelf,"Background toggle");
        Check(!background.GetComponent<Image>().enabled,"Opaque background");
        var choices=background.GetComponentsInChildren<Button>();
        Check(choices.Length==4,"Lobby presets");
        for(int i=0;i<choices.Length;i++)
        {
            var button=choices[i];
            Check(button.image.sprite && button.image.sprite.name=="LobbyView"+i,"Lobby thumbnail "+i);
            Check(button.onClick.GetPersistentTarget(0)==panel && button.onClick.GetPersistentMethodName(0)=="OnClickBackgroundSelect",
                "Background callback "+i);
        }
        Capture(canvas,cam,"Lobby-background");
        panel.OnClickOpenCharacterSelect();
        Check(!background.activeSelf && character.activeInHierarchy,"Character toggle");
        Check(!character.GetComponent<Image>().enabled,"Opaque character backdrop");
        var list=new List<LobbyCharacterData>();
        for(int i=0;i<Field<Sprite[]>(panel,"characterSprites").Length;i++)
            list.Add(new LobbyCharacterData{characterId=i,owned=true});
        panel.OnRecvLobbyCharacterList(list,0);
        Capture(canvas,cam,"Lobby-character");
        Check(Field<Transform>(panel,"characterSlotContent").childCount==list.Count && list.Count>0,"Owned slots");
        panel.OnClickOpenBackgroundSelect();
        Check(background.activeSelf && !character.activeSelf,"Reverse toggle");
        panel.OnRecvLobbyBackgroundSelectResult(1,1);
        Check(!background.activeSelf,"Selection closes");
        panel.OnClickOpenCharacterSelect();
        panel.OnClickOpenCharacterSelect();
        Check(!character.activeSelf,"Toggle off");
        Debug.Log("PREVIEW Lobby both pickers OK");
    }

    static void Capture(Canvas canvas,Camera cam,string name)
    {
        var rt=RenderTexture.GetTemporary(1920,1080,24);
        var old=cam.targetTexture;
        var active=RenderTexture.active;
        var pic=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        try
        {
            cam.targetTexture=rt;
            cam.cullingMask|=LayerMask.GetMask("UI");
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
            canvas.worldCamera=cam;
            canvas.planeDistance=1;
            if(canvas.TryGetComponent<CanvasScaler>(out var scaler)) scaler.enabled=false;
            canvas.scaleFactor=1;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active=rt;
            pic.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            pic.Apply();
            File.WriteAllBytes(Path.Combine(Output,name+".png"),pic.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture=old;
            RenderTexture.active=active;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(pic);
        }
    }
}
#endif
