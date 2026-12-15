#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class CombatReadabilityVerification
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Debug.Log("READABILITY PASS " + message);
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new Exception("Batch only");
        var output = Path.Combine(Path.GetTempPath(), "VectorShowcaseChecks");
        Directory.CreateDirectory(output);
        EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Match/Scenes/Game_TestVersion.unity");
        T Find<T>() where T : Component => Object.FindFirstObjectByType<T>(FindObjectsInactive.Include);
        var hud = Find<InGameUIManager>();
        var read = hud.GetComponent<CombatHudReadout>();
        var counter = ShopReadabilityAuthoring.Get<TMP_Text>(hud, "bulletText");
        Check(read.movementState && !read.movementState.transform.parent.gameObject.activeSelf, "saved hidden movement notice");
        Check(counter.font.faceInfo.styleName == "Regular" && read.health.font == counter.font
            && read.movementState.font == counter.font && read.reloadText.font == counter.font
            && read.reloadText.fontStyle == FontStyles.Normal, "lighter HUD values and labels");
        var badge = Find<TeamLifeBadge>();
        Check(badge.deathMark.GetComponentInChildren<TMP_Text>(true).font != counter.font,
            "portrait death icon keeps its original font");
        read.PresentMovement(true, false);
        Check(read.movementState.transform.parent.gameObject.activeSelf && read.movementState.text == "이동 둔화", "slow");
        read.PresentMovement(true, true);
        Check(read.movementState.text == "기절", "stun takes priority");
        read.PresentMovement(false, false);
        Check(!read.movementState.transform.parent.gameObject.activeSelf, "expired");
        read.PresentReload(false, -1, 30);
        hud.SetBulletText(7, 30);
        Check(read.ammoState.text == "잔탄" && counter.color == Color.white, "above threshold");
        hud.SetBulletText(6, 30);
        Check(read.ammoState.text == "잔탄 부족" && counter.color != Color.white, "20 percent warning");
        read.PresentReload(false, -1, 12);
        Check(read.ammoState.text == "잔탄" && counter.color == Color.white, "switch capacity resets warning");
        hud.SetBulletText(0, 0);
        Check(read.ammoState.text == "탄약 없음", "no reserve");
        hud.SetBulletText(0, 30);
        Check(read.ammoState.text == "탄창 비어 있음", "empty with reserve");
        read.PresentReload(true, 1.21f, 30);
        Check(read.reloadRoot.activeSelf && read.reloadText.text.Contains("1.3"), "tenths countdown " + read.reloadText.text);
        read.PresentReload(true);
        Check(read.reloadText.text == "재장전 중", "no invented spectator countdown");
        read.PresentReload(false);
        Check(!read.reloadRoot.activeSelf && read.ammoState.text == "탄창 비어 있음", "cancel clears timer");

        var crosshairs = Object.FindObjectsByType<VectorCrosshairGraphic>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var cross = crosshairs.First(c => !c.preview);
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var target = typeof(VectorCrosshairGraphic).GetField("targetGap", flags);
        typeof(VectorCrosshairGraphic).GetMethod("Refresh", flags).Invoke(cross, null);
        cross.ShowSpread(.2f, .02f);
        Check((float)target.GetValue(cross) == 12f, "bounded movement cue");
        cross.ShowSpread(.02f, .02f);
        Check((float)target.GetValue(cross) == 0f, "resting gap restored");
        foreach (var preview in crosshairs.Where(c => c.preview))
        {
            preview.ShowSpread(.2f, .02f);
            Check((float)target.GetValue(preview) == 0f, "settings preview unchanged");
        }
        CombatHudAuthoring.Preview(Find<TopInfoUI>(), hud, Find<MatchManager>(), Find<KillLogManager>(),
            Find<CombatFeedbackUI>(), Find<InteractionPromptUI>(), "City", output);
        Debug.Log("READABILITY COMPLETE " + output);
        ShowcaseVerification.Run();
    }
}
#endif
