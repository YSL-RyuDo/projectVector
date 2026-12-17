using System;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static partial class LobbyPolish
{
    public static void UpgradeShowroom()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
        var scene = EditorSceneManager.OpenScene(Lobby);
        font = Get<VectorEventPass>().levelLabel.font;
        solid = Art("Modules/Match/UI/Sprites/HUD/SolidFill.png");
        AuthorShowroom(Get<VectorShopPanel>());
        if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Lobby save");
    }

    public static void UpgradeWeaponReceipt()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
        var scene = EditorSceneManager.OpenScene(Lobby);
        font = Get<VectorEventPass>().levelLabel.font;
        solid = Art("Modules/Match/UI/Sprites/HUD/SolidFill.png");
        AuthorWeaponReceipt(Get<VectorShopPanel>());
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Lobby save");
    }

    static void AuthorWeaponReceipt(VectorShopPanel shop)
    {
        var root = shop.resultPanel.transform;
        shop.resultGrid = root.Find("Window").gameObject;
        shop.weaponReceipt = WeaponFrame(root,out shop.receiptGrade,out shop.receiptName,out shop.receiptStatus);
        var frame = shop.weaponReceipt.transform.parent;
        var draw = shop.sequence;
        var overlay = draw.overlay.transform;
        draw.weaponStage = WeaponFrame(overlay,out draw.weaponGrade,out draw.weaponTitle,out draw.weaponStatus);
        draw.mythStatus = Label(draw.revealBackdrop.transform,"Acquisition","",25,Gold,123,908,540,56);
        draw.positionLabel = Label(overlay,"RevealPosition","",30,Color.white,68,54,280,56);
        draw.positionLabel.characterSpacing = 5;
        draw.positionLabel.gameObject.SetActive(false);
        var all = ArtAt(overlay,"AllResults",solid,new Color32(13,23,42,233),1590,52,260,64);
        all.raycastTarget = true;
        if (!all.TryGetComponent<Button>(out var skip))
        {
            skip = all.gameObject.AddComponent<Button>();
            UnityEditor.Events.UnityEventTools.AddPersistentListener(skip.onClick,draw.ShowAll);
        }
        draw.showAll = skip;
        skip.targetGraphic = all;
        Label(all.transform,"Caption","전체 결과    ESC",23,Color.white,0,0,260,64).alignment = TextAlignmentOptions.Center;
        all.gameObject.SetActive(false);
        overlay.Find("SkipButton").SetAsLastSibling();
        EditorUtility.SetDirty(draw);
        const string iconPath = Base + "Modules/Lobby/Resources/Shop/RewardIcon.mat";
        var iconShader = Resources.Load<Shader>("Shop/RewardIcon");
        if (!iconShader || ShaderUtil.ShaderHasError(iconShader)) throw new Exception("Invalid reward icon shader");
        shop.weaponIconMaterial = AssetDatabase.LoadAssetAtPath<Material>(iconPath);
        if (!shop.weaponIconMaterial)
        {
            shop.weaponIconMaterial = new Material(iconShader);
            AssetDatabase.CreateAsset(shop.weaponIconMaterial,iconPath);
        }
        shop.receiptHint = frame.Find("RotateHint").GetComponent<TMP_Text>();
        shop.receiptFallback = ArtAt(frame,"FallbackArtwork",null,Color.white,710,180,500,500,true);
        shop.receiptFallback.gameObject.SetActive(false);
        StyleResults(shop);
        var action = ArtAt(frame,"Confirm",solid,Color.white,802,922,316,74);
        action.raycastTarget = true;
        if (!action.TryGetComponent<Button>(out var button))
        {
            button = action.gameObject.AddComponent<Button>();
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick,shop.ConfirmResult);
        }
        for (int i=0;i<button.onClick.GetPersistentEventCount();i++)
            if (button.onClick.GetPersistentTarget(i)==shop && button.onClick.GetPersistentMethodName(i)==nameof(shop.CloseDialogs))
                UnityEditor.Events.UnityEventTools.RegisterPersistentListener(button.onClick,i,shop.ConfirmResult);
        button.targetGraphic = action;
        shop.receiptConfirm = button;
        shop.receiptAction = Label(action.transform,"Caption","확인     ESC",27,Ink,0,0,316,74);
        shop.receiptAction.alignment = TextAlignmentOptions.Center;
        EditorUtility.SetDirty(shop);
    }

    static void StyleResults(VectorShopPanel shop)
    {
        var grid = shop.resultGrid.transform;
        var background = GraphicAt<ShopStageGraphic>(shop.resultPanel.transform,"ResultSkyline",0,0,1920,1080);
        background.transform.SetAsFirstSibling();
        background.rectTransform.anchorMin = Vector2.zero;
        background.rectTransform.anchorMax = Vector2.one;
        background.rectTransform.offsetMin = background.rectTransform.offsetMax = Vector2.zero;
        background.material = Resources.Load<Material>("Shop/Showroom");
        background.summary = true;
        grid.GetComponent<Image>().color = Color.clear;
        shop.resultPanel.GetComponent<Image>().color = Ink;
        ((RectTransform)grid).sizeDelta = new Vector2(1740,1040);
        var title = grid.Find("Title").GetComponent<TMP_Text>();
        title.color = Color.white;
        title.fontSize = 54;
        title.characterSpacing = 3;
        Position(title.transform,420,41,900,93);
        title.alignment = TextAlignmentOptions.Center;
        var gold = new Color32(255,215,147,255);
        for (int side=-1;side<=1;side+=2)
        {
            ArtAt(grid,"Rule"+side,solid,new Color32(241,211,152,115),870+side*357-139,87,278,2);
            ArtAt(grid,"Mark"+side,solid,gold,870+side*225-21,85,42,6);
            var diamond = ArtAt(grid,"Diamond"+side,solid,gold,870+side*193,79,12,12);
            diamond.rectTransform.localRotation = Quaternion.Euler(0,0,-45);
        }
        Label(grid,"InspectHint","카드를 선택해 보상을 자세히 확인하세요",24,
            new Color32(201,214,234,255),340,840,1060,55).alignment = TextAlignmentOptions.Center;
        var close = grid.Find("CloseButton").GetComponent<Button>();
        close.targetGraphic.color = gold;
        var caption = close.GetComponentInChildren<TMP_Text>(true);
        caption.color = Ink;
        caption.text = "확인     ESC";
        caption.fontSize = 27;
        Position(close.transform,712,917,316,74);
        for (int i=0;i<shop.resultSlots.Length;i++)
        {
            var slot = shop.resultSlots[i];
            var root = slot.root.transform;
            Position(root,30+340*(i%5),162+337*(i/5),320,315);
            var body = slot.root.GetComponent<Image>();
            body.color = new Color32(26,33,46,255);
            body.raycastTarget = true;
            var band = ArtAt(root,"NamePlate",solid,new Color32(10,17,31,255),0,249,320,66);
            band.transform.SetAsFirstSibling();
            Position(slot.icon.transform,57,34,206,206);
            slot.icon.preserveAspect = true;
            Position(slot.rarity.transform,0,245,320,5);
            slot.gradeLabel = Label(root,"Grade","",21,Color.white,18,4,125,38);
            slot.acquisition = Label(root,"Acquisition","",20,Color.white,137,4,165,38);
            slot.acquisition.alignment = TextAlignmentOptions.MidlineRight;
            Position(slot.label.transform,8,253,304,52);
            slot.label.alignment = TextAlignmentOptions.Center;
            slot.label.textWrappingMode = TextWrappingModes.NoWrap;
            slot.label.enableAutoSizing = true;
            slot.label.fontSizeMin = 16;
            slot.label.fontSize = slot.label.fontSizeMax = 25;
            if (!slot.root.TryGetComponent<Button>(out var inspect))
            {
                inspect = slot.root.AddComponent<Button>();
                UnityEditor.Events.UnityEventTools.AddIntPersistentListener(inspect.onClick,shop.OpenResult,i);
            }
            inspect.targetGraphic = body;
            var colors = inspect.colors;
            colors.colorMultiplier = 1.7f;
            colors.normalColor = new Color(.59f,.59f,.59f);
            colors.pressedColor = new Color(.43f,.43f,.43f);
            colors.highlightedColor = new Color(.78f,.89f,1f);
            colors.selectedColor = colors.highlightedColor;
            colors.fadeDuration = .10f;
            inspect.colors = colors;
        }
    }

    static VectorShopPreview WeaponFrame(Transform root,out TMP_Text grade,out TMP_Text title,out TMP_Text status)
    {
        var stage = GraphicAt<ShopStageGraphic>(root,"WeaponReceipt",0,0,1920,1080);
        stage.material = Resources.Load<Material>("Shop/Showroom");
        stage.raycastTarget = true;
        var r = stage.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;

        // The square preview and typography share the same reference centre on wide displays.
        var frame = ArtAt(r,"Frame",solid,Color.clear,0,0,1920,1080).rectTransform;
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(.5f,.5f);
        frame.anchoredPosition = Vector2.zero;
        var model = GraphicAt<RawImage>(frame,"Model",310,-219,1300,1300);
        model.raycastTarget = true;
        if (!model.TryGetComponent<VectorShopPreview>(out var preview))
            preview = model.gameObject.AddComponent<VectorShopPreview>();
        preview.studio = stage;

        TMP_Text Center(string name,int size,float y,float w,float h)
        {
            var text = Label(frame,name,"",size,Color.white,960-w*.5f,y,w,h);
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }
        grade = Center("Grade",32,72,580,64);
        grade.characterSpacing = 5;
        title = Center("SkinName",78,704,1280,104);
        title.enableAutoSizing = true;
        title.fontSizeMax = 78;
        title.fontSizeMin = 38;
        status = Center("Acquisition",28,813,1080,54);
        Label(frame,"RotateHint","드래그하여 회전",22,new Color32(196,209,226,235),80,934,400,50);
        stage.gameObject.SetActive(false);
        return preview;
    }

    static void AuthorShowroom(VectorShopPanel shop)
    {
        const string path = Base + "Modules/Lobby/Resources/Shop/Showroom.mat";
        var shader = Resources.Load<Shader>("Shop/Showroom");
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new Exception("Invalid showroom shader");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat,path);
        }
        mat.SetTexture("_City",Region("City").texture);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssetIfDirty(mat);

        AuthorWeaponReceipt(shop);
        var draw = shop.sequence;
        var preview = shop.preview;
        var art = new[] { Character("InitiatorIllustrationCard"),Character("ControllerIllustrationCard"),
            Character("SentinelIllustrationCard"),Character("DuelistIllustrationCard") };
        foreach (var stage in new[] { preview.studio,draw.spotlight })
        {
            stage.material = mat;
            stage.portraits = art;
            stage.raycastTarget = false;
            stage.transform.SetAsFirstSibling();
            var rect = stage.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        Position(preview.transform,609,140,778,778);
        var hint = preview.transform.parent.Find("RotateHint");
        if (hint) Position(hint,766,949,565,46);
        shop.description.richText = true;
        shop.description.color = Ink;
        var buy = preview.transform.parent.Find("PurchaseSelected").GetComponent<Button>();
        buy.targetGraphic.color = Ink;

        Position(draw.revealPreview.transform,710,0,1080,1080);
        var back = draw.revealBackdrop.transform;
        draw.label.transform.SetParent(back,false);
        Position(draw.label.transform,115,664,522,148);
        draw.label.font = font;
        draw.label.text = "";
        draw.label.alignment = TextAlignmentOptions.MidlineLeft;
        draw.label.color = new Color32(255,250,238,255);
        draw.label.fontSize = draw.label.fontSizeMax = 104;
        draw.label.fontSizeMin = 34;
        draw.label.enableAutoSizing = true;
        draw.label.textWrappingMode = TextWrappingModes.NoWrap;
        draw.label.overflowMode = TextOverflowModes.Ellipsis;
        var gold = new Color32(255,211,134,255);
        draw.mythGrade = Label(back,"Rarity","",29,gold,123,603,521,57);
        draw.mythGrade.characterSpacing = 6;
        draw.mythCategory = Label(back,"Collection","",32,new Color32(219,226,240,255),123,830,532,60);
        var button = draw.overlay.transform.Find("SkipButton").GetComponent<Button>();
        Position(button.transform,1570,955,274,68);
        button.targetGraphic.color = gold;
        var caption = button.GetComponentInChildren<TMP_Text>(true);
        caption.fontSize = 24;
        caption.color = Ink;
        caption.alignment = TextAlignmentOptions.Center;
        button.transform.SetAsLastSibling();
    }
}
