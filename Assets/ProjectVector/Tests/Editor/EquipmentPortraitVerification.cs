#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class EquipmentPortraitVerification
{
    const string Root = "Assets/ProjectVector/";
    static T Field<T>(Component owner, string name) where T : UnityEngine.Object =>
        (T)new SerializedObject(owner).FindProperty(name).objectReferenceValue;

    public static void BakeAndVerify()
    {
        EquipmentPortraitBaker.Bake();
        BakeChatAndVerify();
    }

    public static void BakeChatAndVerify()
    {
        EquipmentPortraitBaker.BakeChatTabs();
        Run();
    }

    public static void Run()
    {
        var output = Environment.GetEnvironmentVariable("VECTOR_ART_QA");
        if (!Application.isBatchMode || string.IsNullOrEmpty(output))
            throw new InvalidOperationException("Use a batch editor with VECTOR_ART_QA set.");
        Directory.CreateDirectory(output);
        var scene = EditorSceneManager.OpenScene(Root + "Modules/Match/Scenes/Game_TestVersion.unity");
        var store = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<StorePanelUI>(true)).First();
        EquipmentIconsAuthoring.Render(Field<GameObject>(store, "storePanelRoot"), Path.Combine(output, "Store.png"));

        scene = EditorSceneManager.OpenScene(Root + "Modules/Lobby/Scenes/Lobby.unity");
        var chat = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<ChatPanelController>(true)).First();
        var buttons = new[] { "lobbyTabButton", "roomTabButton", "friendsTabButton" }
            .Select(key => Field<Button>(chat, key)).ToArray();
        var apply = typeof(ChatPanelController).GetMethod("SetTabSelected", BindingFlags.NonPublic | BindingFlags.Instance);
        var panel = Field<GameObject>(chat, "_chatPanel");
        var images = panel.GetComponentsInChildren<Image>(true)
            .Concat(Field<GameObject>(chat, "_chatButton").GetComponentsInChildren<Image>(true));
        var paths = images.Where(image => image.sprite).Select(image => AssetDatabase.GetAssetPath(image.sprite)).ToHashSet();
        foreach (string name in new[] { "btn", "message_list", "input", "scrollbar", "close_btn", "send_btn" })
        {
            if (!paths.Contains(Root + $"Shared/UI/Chat/Sprites/ui_chat_{name}.png"))
                throw new InvalidOperationException("Missing team chat artwork " + name);
        }
        Debug.Log("CHAT verified six team sprites");
        chat.SetRoomChatContext(LobbyRoomChatKind.None, 0, "");
        if (buttons[1].gameObject.activeSelf || buttons[0].transform.localPosition == buttons[2].transform.localPosition)
            throw new InvalidOperationException("Unexpected tabs outside a room");
        chat.OnRecvLobbyChat(100, "루나", "함께 일반전 하실 분 계신가요?");
        chat.OnRecvLobbyChat(101, "리오", "저요! 지금 접속 중인 친구가 한 명 더 있는데 같이 초대해도 괜찮을까요? 금방 들어올 수 있어요.");
        chat.OnRecvLobbyChat(100, "루나", "좋아요. 준비되면 알려 주세요!");
        EquipmentIconsAuthoring.Render(panel, Path.Combine(output, "ChatLobby.png"), null, new Rect(24, 32, 560, 548));
        chat.SetRoomChatContext(LobbyRoomChatKind.ReadyRoom, 10, "");
        if (!buttons[1].gameObject.activeSelf || buttons.Select(b => b.transform.localPosition).Distinct().Count() != 3)
            throw new InvalidOperationException("Room tabs overlap");
        for (int active = 0; active < buttons.Length; active++)
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                apply.Invoke(chat, new object[] { buttons[i], active == i });
                var expected = Resources.Load<Sprite>(active == i ? "Chat/ChatTabSelected" : "Chat/ChatTabNormal");
                if (!expected || buttons[i].image.sprite != expected)
                    throw new InvalidOperationException("Incorrect tab sprite on " + buttons[i].name);
            }
            EquipmentIconsAuthoring.Render(panel, Path.Combine(output, $"Chat{active}.png"), null, new Rect(24, 504, 560, 78));
        }
        Debug.Log("PORTRAIT UI checked");
        VectorShopVerification.Run();
        MapSignVerification.Run();
    }
}
#endif
