using System.Linq;
using UnityEditor.Events;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static partial class LobbyPolish
{
    static void BuildColorCatalog(VectorShopNavigation nav)
    {
        var shop = nav.shop;
        var products = nav.products.ToList();
        var rewards = shop.rewardSlots.ToList();
        for (int id=100;id<116;id++)
        {
            int reference = 100+(id-100)%4;
            int index = OutfitPalette.Index(OutfitPalette.Character(id),1+(id-100)/4);
            void AddCard(System.Collections.Generic.List<VectorShopSlot> slots, bool catalog)
            {
                var card = slots.FirstOrDefault(s=>s.itemId==id);
                if (card==null)
                {
                    var source = slots.Single(s=>s.itemId==reference);
                    var instance = Object.Instantiate(source.root,source.root.transform.parent,false);
                    instance.name = (catalog ? "Product_" : "Reward_")+id;
                    var t = instance.transform;
                    card = new VectorShopSlot {
                        itemId=id, root=instance, icon=t.Find(source.icon.name).GetComponent<Image>(),
                        label=t.Find(source.label.name).GetComponent<TMP_Text>(),
                        rarity=t.Find(source.rarity.name).GetComponent<Image>(),
                        gradeLabel=catalog ? t.Find("Grade").GetComponent<TMP_Text>() : null
                    };
                    var button = instance.GetComponent<Button>();
                    button.onClick = new Button.ButtonClickedEvent();
                    if (catalog) UnityEventTools.AddIntPersistentListener(button.onClick,nav.OpenProduct,id);
                    else UnityEventTools.AddIntPersistentListener(button.onClick,shop.SelectReward,id);
                    slots.Add(card);
                }
                var swatch = ArtAt(card.root.transform,"Dye",solid,OutfitPalette.Swatches[index],
                    catalog ? 290 : 108, catalog ? 18 : 9, catalog ? 44 : 24, catalog ? 14 : 9);
                swatch.transform.SetAsLastSibling();
                card.icon.sprite = shop.characterCards[reference-100];
                card.label.text = OutfitPalette.Heroes[index%4]+" · "+OutfitPalette.Names[index];
            }
            AddCard(products,true);
            AddCard(rewards,false);
        }
        nav.products = products.OrderBy(s=>s.itemId).ToArray();
        shop.rewardSlots = rewards.ToArray();
        var group = (RectTransform)shop.rarityGroups[0].transform;
        var first = rewards.Where(s=>s.root.transform.parent==group).OrderBy(s=>s.itemId).ToArray();
        float height = 40+Mathf.CeilToInt(first.Length/3f)*166;
        group.sizeDelta = new Vector2(440,height);
        group.GetComponent<LayoutElement>().preferredHeight = height;
        ((RectTransform)group.Find("GradeHeading")).anchoredPosition = new Vector2(0,height/2-16);
        for (int i=0;i<first.Length;i++)
            ((RectTransform)first[i].root.transform).anchoredPosition = new Vector2(-148+i%3*148,height/2-117-i/3*166);
        ((RectTransform)shop.probabilityText.transform.parent).sizeDelta = new Vector2(0,3100);
    }

    static void FitLabel(TMP_Text text,float min,float max)
    {
        text.enableAutoSizing = true;
        text.fontSizeMin = min;
        text.fontSizeMax = max;
    }

    static void BuildWardrobe(CareerTabsPresentation v)
    {
        var root = v.milestoneSeason.transform.parent;
        v.previousBadges = ActionAt(root,"PreviousBadges","<",650,327,43,40);
        v.nextBadges = ActionAt(root,"NextBadges",">",815,327,43,40);
        v.badgePage = Label(root,"BadgePage","1 / 4",20,Ink,693,327,122,40);
        v.badgePage.alignment = TextAlignmentOptions.Center;
        foreach (var card in v.milestones)
            FitLabel(card.button.transform.Find("Title").GetComponent<TMP_Text>(),15,23);
        FitLabel(v.milestoneTitle,19,30);
        FitLabel(v.milestoneDescription,17,22);

        var nav = Get<VectorShopNavigation>();
        foreach (var label in nav.GetComponentsInChildren<TMP_Text>(true))
            if (label.text.Contains("캐릭터 외형")) label.text = label.text.Replace("캐릭터 외형","의상 색상 스킨");

        BuildColorCatalog(nav);
        var owner = Get<CharacterPanelController>();
        var so = new SerializedObject(owner);
        var detail = (GameObject)so.FindProperty("detail").objectReferenceValue;
        var skin = (GameObject)so.FindProperty("c_skinPanel").objectReferenceValue;
        if (!owner.TryGetComponent<CharacterWardrobe>(out var w)) w = owner.gameObject.AddComponent<CharacterWardrobe>();
        owner.wardrobe = w;
        var panel = ArtAt(detail.transform,"Wardrobe",solid,new Color32(25,39,58,226),130,421,378,306).transform;
        w.choices = panel.gameObject;
        Label(panel,"Heading","의상 색상",23,Color.white,20,6,220,42);
        Label(panel,"Hint","3D 미리보기",17,new Color32(170,207,221,255),245,6,120,42);
        w.basic = ActionAt(panel,"Basic","기본 색상",18,53,342,46);
        w.colors = new Button[4];
        w.swatches = new Image[4];
        w.colorNames = new TMP_Text[4];
        for(int i=0;i<4;i++)
        {
            var button = ActionAt(panel,i==0?"Alternate":"Color"+i,"",18+175*(i%2),108+59*(i/2),167,50);
            w.colors[i] = button;
            w.swatches[i] = ArtAt(button.transform,"Color",solid,Color.white,0,0,7,50);
            w.colorNames[i] = button.GetComponentInChildren<TMP_Text>(true);
            FitLabel(w.colorNames[i],16,20);
        }
        w.apply = ActionAt(panel,"Equip","장착",18,234,342,53);
        w.apply.image.color = new Color32(43,144,175,255);
        w.applyText = w.apply.GetComponentInChildren<TMP_Text>();

        w.selection = Get<SkinSelectionPanelUI>();
        var rows = skin.transform.Find("Left/Scroll View/Viewport/Content");
        rows.Find("Skin Item 1/Text (TMP) (1)").GetComponent<TMP_Text>().text = "기본 색상";
        var stripe = rows.Find("Skin Item 1/Image (1)").GetComponent<RectTransform>();
        var picker = new SerializedObject(w.selection);
        var buttons = picker.FindProperty("skinButtons");
        buttons.arraySize = 5;
        w.presetSwatches = new Image[4];
        w.presetColors = new TMP_Text[4];
        var template = rows.Find("Skin Item 1 (1)");
        for (int i=1;i<=4;i++)
        {
            string key = "Skin Item 1 ("+i+")";
            var row = rows.Find(key);
            if (!row) { row = Object.Instantiate(template,rows,false); row.name = key; }
            row.gameObject.SetActive(true);
            var b = row.GetComponent<Button>();
            buttons.GetArrayElementAtIndex(i).objectReferenceValue = b;
            if(i>2)
            {
                b.onClick = new Button.ButtonClickedEvent();
                UnityEventTools.AddIntPersistentListener(b.onClick,w.selection.SelectSkin,i);
            }
            var other = row.Find("Image (1)").GetComponent<RectTransform>();
            other.anchorMin = stripe.anchorMin;
            other.anchorMax = stripe.anchorMax;
            other.pivot = stripe.pivot;
            other.sizeDelta = stripe.sizeDelta;
            other.anchoredPosition = stripe.anchoredPosition;
            w.presetSwatches[i-1] = other.GetComponent<Image>();
            w.presetColors[i-1] = row.Find("Text (TMP) (1)").GetComponent<TMP_Text>();
            FitLabel(w.presetColors[i-1],15,21);
            row.Find("Image (2)/Text (TMP)").GetComponent<TMP_Text>().text = "신화";
        }
        picker.ApplyModifiedPropertiesWithoutUndo();
        w.presetTitle = skin.transform.Find("Right/Image (1)/Text (TMP) (1)").GetComponent<TMP_Text>();
        w.presetInfo = skin.transform.Find("Right/Image (1)/Text (TMP) (2)").GetComponent<TMP_Text>();
        w.presetApply = skin.transform.Find("Apply Button").GetComponent<Button>();
        w.presetApplyText = w.presetApply.GetComponentInChildren<TMP_Text>(true);
        FitLabel(w.presetApplyText,16,26);
    }
}
