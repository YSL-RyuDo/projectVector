#if UNITY_EDITOR
using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public static class DeathmatchModeAuthoring
{
    static T Ref<T>(Object owner,string name) where T:Object => new SerializedObject(owner).FindProperty(name).objectReferenceValue as T;
    static RectTransform Rect(string name,Transform parent,Vector2 anchor,Vector2 pivot,Vector2 position,Vector2 size)
    {
        var obj=new GameObject(name,typeof(RectTransform)); var r=(RectTransform)obj.transform;
        r.SetParent(parent,false);r.anchorMin=r.anchorMax=anchor;r.pivot=pivot;r.anchoredPosition=position;r.sizeDelta=size;return r;
    }
    static Image Image(RectTransform rect,Color color) {var image=rect.gameObject.AddComponent<Image>();image.color=color;return image;}
    static TMP_Text Label(string name,Transform parent,TMP_FontAsset font,string text,Vector2 position,Vector2 size,float fontSize,Color color)
    {
        var rect=Rect(name,parent,Vector2.up,Vector2.up,position,size);
        var label=rect.gameObject.AddComponent<TextMeshProUGUI>();label.font=font;label.text=text;label.fontSize=fontSize;
        label.color=color;label.raycastTarget=false;label.alignment=TextAlignmentOptions.MidlineLeft;
        label.textWrappingMode=TextWrappingModes.NoWrap;return label;
    }
    public static void Run()
    {
        if(!Application.isBatchMode) throw new Exception("Batch only; preserve open editor scenes");
        var scene=EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Lobby/Scenes/Lobby.unity");
        var game=Object.FindObjectsByType<GamePanelController>(FindObjectsInactive.Include,FindObjectsSortMode.None).Single();
        var normal=Ref<Button>(game,"normalGameButton");var start=Ref<Button>(game,"matchmakingStartButton");
        normal.GetComponentInChildren<TMP_Text>(true).text="일반";
        var menu=normal.GetComponent<NormalModeMenu>()??normal.gameObject.AddComponent<NormalModeMenu>();
        if(menu.panel) Object.DestroyImmediate(menu.panel);
        var normalRect=(RectTransform)normal.transform; Canvas.ForceUpdateCanvases();
        float width=Mathf.Max(220,normalRect.rect.width);
        var panel=Rect("NormalModeDropdown",normal.transform,Vector2.zero,Vector2.up,new Vector2(0,-3),new Vector2(width,226));
        Image(panel,new Color(.08f,.085f,.095f));
        var font=normal.GetComponentInChildren<TMP_Text>(true).font;
        Button Row(string name,string title,string count,string type,int index,out GameObject check,out Image background)
        {
            var row=Rect(name,panel,Vector2.up,Vector2.up,new Vector2(0,-index*76),new Vector2(width,74));
            background=Image(row,new Color(.10f,.105f,.12f));var button=row.gameObject.AddComponent<Button>();button.targetGraphic=background;
            var colors=button.colors;colors.normalColor=Color.white;colors.highlightedColor=new Color(1.18f,1.18f,1.18f);colors.pressedColor=new Color(.8f,.8f,.8f);colors.selectedColor=Color.white;button.colors=colors;
            var marker=Rect("SelectedCheck",row,Vector2.up,Vector2.up,Vector2.zero,new Vector2(19,74));Image(marker,new Color(1,.82f,.24f));
            var shortStroke=Rect("CheckShort",marker,Vector2.up,new Vector2(.5f,.5f),new Vector2(6,-39),new Vector2(3,9));Image(shortStroke,new Color(.1f,.11f,.13f));shortStroke.localEulerAngles=new Vector3(0,0,40);
            var longStroke=Rect("CheckLong",marker,Vector2.up,new Vector2(.5f,.5f),new Vector2(12,-36),new Vector2(3,15));Image(longStroke,new Color(.1f,.11f,.13f));longStroke.localEulerAngles=new Vector3(0,0,-40);
            Label("Title",row,font,title,new Vector2(27,-6),new Vector2(width-35,31),23,new Color(.9f,.9f,.91f));
            var badge=Rect("PlayerCount",row,Vector2.up,Vector2.up,new Vector2(27,-41),new Vector2(42,23));Image(badge,new Color(.58f,.59f,.58f));
            Label("Text",badge,font,count,new Vector2(3,0),new Vector2(39,23),16,new Color(.1f,.11f,.12f));
            var kind=Rect("ModeType",row,Vector2.up,Vector2.up,new Vector2(75,-41),new Vector2(54,23));Image(kind,index==2?new Color(.12f,.46f,.44f):index==0?new Color(.26f,.35f,.56f):new Color(.6f,.24f,.28f));
            Label("Text",kind,font,type,new Vector2(4,0),new Vector2(50,23),16,Color.white);
            check=marker.gameObject;return button;
        }
        menu.deathmatchButton=Row("Deathmatch","데스매치","6인","개인전",0,out menu.deathmatchCheck,out menu.deathmatchBackground);
        menu.demolitionButton=Row("Demolition","일반 폭파","3v3","전술",1,out menu.demolitionCheck,out menu.demolitionBackground);
        menu.trainButton=Row("Train","열차 호송","3v3","호송",2,out menu.trainCheck,out menu.trainBackground);
        menu.panel=panel.gameObject;menu.controller=game;
        menu.modeDescription=Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault(t=>t.text=="3대3 팀 전투" || t.text=="6인 개인전 · 30킬 또는 5분");
        var old=start.transform.Find("SelectedNormalMode");if(old)Object.DestroyImmediate(old.gameObject);
        menu.selectionText=Label("SelectedNormalMode",start.transform,font,"일반 폭파 · 3대3",new Vector2(0,30),new Vector2(((RectTransform)start.transform).rect.width,28),18,new Color(.18f,.20f,.23f));
        menu.selectionText.alignment=TextAlignmentOptions.Center;
        menu.Select(false);menu.Close();normal.transform.SetAsLastSibling();
        var serialized=new SerializedObject(game);serialized.FindProperty("normalModeMenu").objectReferenceValue=menu;
        serialized.FindProperty("selectedModeButtonColor").colorValue=new Color(.74f,.14f,.19f,1);
        serialized.FindProperty("unselectedModeButtonColor").colorValue=new Color(.26f,.28f,.31f,1);
        serialized.ApplyModifiedPropertiesWithoutUndo();EditorUtility.SetDirty(game);EditorUtility.SetDirty(menu);
        if(!EditorSceneManager.SaveScene(scene))throw new Exception("Lobby save failed");
        AssetDatabase.SaveAssets();Debug.Log("DEATHMATCH_MODE_AUTHORING_PASS: saved two-level mode selection");
    }
}
#endif
