using System;
using System.IO;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static partial class LobbyPolish
{
    public static void Upgrade()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
        var scene = EditorSceneManager.OpenScene(Lobby);
        font = Get<VectorEventPass>().levelLabel.font;
        solid = Art("Modules/Match/UI/Sprites/HUD/SolidFill.png");
        BuildInsights();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new IOException(Lobby);
        Verify();
    }

    static Button ActionAt(Transform parent, string name, string text, float x,float y,float w,float h)
    {
        var image = ArtAt(parent,name,solid,new Color32(36,62,85,255),x,y,w,h);
        image.raycastTarget = true;
        if (!image.TryGetComponent<Button>(out var button)) button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Label(image.transform,"Title",text,20,Color.white,0,0,w,h).alignment = TextAlignmentOptions.Center;
        return button;
    }

    static void BuildInsights()
    {
        var v = Get<CareerTabsPresentation>();
        BuildWardrobe(v);
        foreach (var m in v.milestones)
        {
            m.medalEdge.gameObject.SetActive(false);
            m.badge = GraphicAt<CareerMedal>(m.button.transform,"Badge",47,17,120,100);
        }
        v.detailMedal.gameObject.SetActive(false);
        v.detailBadge = GraphicAt<CareerMedal>(v.detailMedal.transform.parent,"Badge",162,89,180,150);
        foreach (var badge in v.milestoneSeason.transform.parent.GetComponentsInChildren<CareerMedal>(true))
            if (!badge.TryGetComponent<CanvasRenderer>(out _)) badge.gameObject.AddComponent<CanvasRenderer>();
        var root = v.historyEmpty.transform.parent;
        if (!root.TryGetComponent<CareerInsights>(out var ui)) ui = root.gameObject.AddComponent<CareerInsights>();
        v.insights = ui;
        ui.open = ActionAt(root,"ShowStatistics","캐릭터별 통계",317,183,202,44);
        var track = ArtAt(root,"RoundTimeline",solid,Ink,620,850,1160,108).transform;
        ui.timeline = track.gameObject;
        ui.caption = Label(track,"Caption","",20,Color.white,20,0,168,108);
        ui.previous = ActionAt(track,"Previous","<",188,32,38,44);
        ui.next = ActionAt(track,"Next",">",1110,32,38,44);
        ui.columns = new CareerInsights.Column[17];
        for (int i=0; i<ui.columns.Length; ++i)
        {
            float x = 231+51*i;
            var column = ui.columns[i] = new CareerInsights.Column();
            column.number = Label(track,"Number"+i,"",16,Color.white,x,2,51,25);
            column.reason = Label(track,"Reason"+i,"",16,Color.white,x,63,51,24);
            column.score = Label(track,"Score"+i,"",16,Color.white,x,84,51,22);
            column.number.alignment = column.reason.alignment = column.score.alignment = TextAlignmentOptions.Center;
            column.bar = ArtAt(track,"Lead"+i,solid,Color.white,x+8,27,35,35);
            column.bar.type = Image.Type.Filled;
            column.bar.fillMethod = Image.FillMethod.Vertical;
            column.bar.fillOrigin = (int)Image.OriginVertical.Bottom;
        }
        ui.timeline.SetActive(false);
        Position(v.scoreGuide.transform,622,958,1156,48);
        var panel = ArtAt(root,"CharacterStatistics",solid,new Color32(233,237,240,255),140,178,1640,782);
        panel.raycastTarget = true;
        ui.dashboard = panel.gameObject;
        var t = panel.transform;
        t.SetAsLastSibling();
        Label(t,"Title","캐릭터별 전투 통계",30,Ink,27,8,340,74);
        ui.scope = Label(t,"Scope","",19,Ink,360,8,980,74);
        ui.close = ActionAt(t,"Close","경기 전적",1440,22,175,46);
        var roles = new[]{"Initiator","Controller","Sentinel","Duelist"};
        var names = new[]{"한별","세린","하은","도희"};
        Color32[] tones = { new(36,106,125,255), new(56,89,135,255), new(91,65,136,255), new(183,83,57,255) };
        var muted = new Color32(78,95,112,255);
        ui.cards = new CareerInsights.Card[4];
        for (int i=0; i<4; i++)
        {
            var card = ui.cards[i] = new CareerInsights.Card();
            var p = ArtAt(t,roles[i],solid,Color.white,24+402*i,94,386,638).transform;
            var crop = ArtAt(p,"Portrait",solid,tones[i],0,0,386,258);
            if (!crop.TryGetComponent<RectMask2D>(out _)) crop.gameObject.AddComponent<RectMask2D>();
            // Match face scales across bust and half-length source illustrations.
            bool wide = i == 1 || i == 2;
            float width = wide ? 653 : 345;
            ArtAt(crop.transform,"Artwork",Character(roles[i]+"IllustrationCard"),Color.white,
                wide ? (386-width)/2 : 0,wide ? -56 : -1,width,width,true);
            ArtAt(p,"Stripe",solid,tones[i],0,258,386,4);
            Label(p,"Name",names[i],30,Ink,24,270,120,57);
            card.record = Label(p,"Record","",19,muted,133,270,228,57);
            card.record.alignment = TextAlignmentOptions.MidlineRight;
            Label(p,"KDALabel","누적 처치 / 데스 / 도움",17,muted,24,334,225,32);
            Label(p,"DamageLabel","평균 피해",17,muted,240,334,121,32).alignment = TextAlignmentOptions.MidlineRight;
            card.kda = Label(p,"KDA","",24,Ink,24,366,222,46);
            card.kda.enableAutoSizing = true;
            card.kda.fontSizeMin = 14;
            card.kda.fontSizeMax = 24;
            card.damage = Label(p,"Damage","",24,Ink,246,366,115,46);
            card.damage.alignment = TextAlignmentOptions.MidlineRight;
            card.scores = new TMP_Text[3];
            card.bars = new Image[3];
            string[] labels = {"공격","스킬","협력"};
            for (int j=0; j<3; j++)
            {
                float y = 430+63*j;
                Label(p,"Axis"+j,labels[j],19,muted,24,y,103,34);
                card.scores[j] = Label(p,"Value"+j,"",21,Ink,172,y,190,34);
                card.scores[j].alignment = TextAlignmentOptions.MidlineRight;
                var rail = ArtAt(p,"Rail"+j,solid,new Color32(225,231,236,255),24,y+40,338,7);
                var bar = card.bars[j] = ArtAt(rail.transform,"Share",solid,tones[i],0,0,338,7);
                bar.type = Image.Type.Filled;
                bar.fillMethod = Image.FillMethod.Horizontal;
                bar.fillOrigin = (int)Image.OriginHorizontal.Left;
            }
        }
        ui.dashboard.SetActive(false);
        var shop = Get<VectorShopPanel>();
        foreach (var slot in shop.rewardSlots)
        {
            slot.label.enableAutoSizing = true;
            slot.label.fontSizeMin = 12;
            slot.label.fontSizeMax = 16;
            slot.label.textWrappingMode = TextWrappingModes.NoWrap;
            slot.label.overflowMode = TextOverflowModes.Ellipsis;
        }
        var preview = shop.preview;
        Position(preview.transform,609,140,778,778);
        var light = GraphicAt<ShopStageGraphic>(preview.transform.parent,"PreviewLight",516,74,962,870);
        light.transform.SetSiblingIndex(0);
        if (preview.studio && shop.sequence.spotlight) AuthorShowroom(shop);
        var hint = preview.transform.parent.Find("RotateHint");
        if (hint) hint.GetComponent<TMP_Text>().text = "드래그 회전     /     휠 확대·축소     /     더블클릭 초기화";
    }
}
