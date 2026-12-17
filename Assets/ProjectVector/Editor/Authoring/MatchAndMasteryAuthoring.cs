using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public static partial class LobbyPolish
{
    public static void UpgradePresentation()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch only");
        var scene=EditorSceneManager.OpenScene(Lobby);
        font=Get<VectorEventPass>().levelLabel.font;
        solid=Art("Modules/Match/UI/Sprites/HUD/SolidFill.png");
        var wardrobe=Get<CharacterWardrobe>();
        var root=ArtAt(wardrobe.choices.transform.parent,"Hero mastery",solid,new Color32(19,33,52,235),130,739,378,138).transform;
        if(!root.TryGetComponent<HeroMastery>(out var card))card=root.gameObject.AddComponent<HeroMastery>();
        wardrobe.mastery=card;
        card.emblem=GraphicAt<CareerMedal>(root,"Insignia",9,4,74,72);
        card.level=Label(root,"Title","숙련도",22,Color.white,89,6,278,37);
        card.progress=Label(root,"Points","0 / 100 P",17,new Color32(157,226,242,255),90,39,251,27);
        ArtAt(root,"Track",solid,new Color32(59,81,102,255),17,78,344,6);
        card.fill=ArtAt(root,"Progress",solid,new Color32(100,220,246,255),17,78,344,6);
        card.fill.type=Image.Type.Filled;
        card.fill.fillMethod=Image.FillMethod.Horizontal;
        card.fill.fillOrigin=0;
        card.next=Label(root,"Milestone","",18,Color.white,17,89,344,39);
        FitLabel(card.next,14,18);
        root.gameObject.SetActive(false);
        var preview=Get<VectorShopPanel>().preview;
        preview.studio=preview.transform.parent.Find("PreviewLight").GetComponent<ShopStageGraphic>();
        var draw=Get<VectorShopPanel>().sequence;
        if(!draw.TryGetComponent<AudioSource>(out var audio)) audio=draw.gameObject.AddComponent<AudioSource>();
        audio.playOnAwake=false;
        draw.revealSound=audio;
        StageAuthoring.BindShopSounds(draw);
        draw.spotlight=GraphicAt<ShopStageGraphic>(draw.revealBackdrop.transform,"RevealLight",479,75,962,870);
        AuthorShowroom(Get<VectorShopPanel>());
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Lobby save");
        StageAuthoring.UpgradeScenes();
    }
}

public static partial class StageAuthoring
{
    public static void UpgradeScenes()
    {
        if(!Application.isBatchMode)throw new InvalidOperationException("Batch only");
        var scene=EditorSceneManager.OpenScene(Root+"Modules/Match/Scenes/Game_TestVersion.unity");
        var moments=Object.FindFirstObjectByType<CombatMoments>(FindObjectsInactive.Include);
        var edge=Box(moments.transform,"Vital edge",0,0,1920,1080);
        edge.SetAsFirstSibling();
        moments.lowHealth=Ensure<VitalEdge>(edge);
        moments.lowHealth.color=new Color32(215,38,42,255);
        moments.lowHealth.raycastTarget=false;
        moments.lowHealth.enabled=false;
        moments.tension=AssetDatabase.LoadAssetAtPath<AudioClip>(Root+"Shared/Characters/Effects/Controller/Controller/Forest/BreathingMist.wav");
        var observer=Object.FindFirstObjectByType<ObserverView>(FindObjectsInactive.Include);
        observer.shortcuts=observer.live.transform.Find("Player feed").GetComponentsInChildren<TMP_Text>(true)
            .First(t=>t.text.Contains("선수 선택") || t.name=="Director controls");
        observer.shortcuts.name="Director controls";
        observer.shortcuts.enableAutoSizing=true;
        observer.shortcuts.fontSizeMin=13;
        observer.shortcuts.fontSizeMax=17;
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Match save");
        scene=EditorSceneManager.OpenScene(Root+"Modules/Results/Scenes/Result.unity");
        var seq=Object.FindFirstObjectByType<ResultVictorySequence>(FindObjectsInactive.Include);
        foreach(var image in Object.FindObjectsByType<Image>(FindObjectsInactive.Include,FindObjectsSortMode.None))
            if(image.name=="BackgroundImage" && !image.GetComponent<Button>())image.raycastTarget=false;
        var controls=Box(seq.routePlan.transform,"Playback",0,-364,660,64);
        var background=Ensure<Image>(controls);
        background.color=Panel;
        seq.prevClip=Action(Box(controls,"Previous",-267,0,112,52),"이전");
        seq.pauseClip=Action(Box(controls,"Pause",-139,0,134,52),"일시정지");
        seq.rateClip=Action(Box(controls,"Speed",-14,0,100,52),"1.0x");
        seq.playback=Text(Box(controls,"Time",120,0,160,52),"",20,Ice);
        seq.nextClip=Action(Box(controls,"Next",267,0,112,52),"다음");
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Result save");
    }
}
