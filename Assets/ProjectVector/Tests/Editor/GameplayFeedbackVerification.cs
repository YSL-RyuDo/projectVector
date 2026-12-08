#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class GameplayFeedbackVerification
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly StringBuilder Report = new();
    static void Check(bool pass, string message) { if (!pass) throw new Exception(message); Report.AppendLine("PASS " + message); }
    static void Call(object obj, string method, params object[] args) => obj.GetType().GetMethod(method, Flags).Invoke(obj, args);
    static void Set(object obj, string field, object value) => obj.GetType().GetField(field, Flags).SetValue(obj, value);
    public static void RenderWalks()
    {
        if (!Application.isBatchMode) throw new Exception("Batch only");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("CaptureCamera").AddComponent<Camera>();
        camera.backgroundColor = new Color(.18f, .2f, .24f); camera.clearFlags = CameraClearFlags.SolidColor;
        camera.orthographic = true; camera.orthographicSize = 1.1f; camera.nearClipPlane = .01f; camera.farClipPlane = 30;
        var light = new GameObject("CaptureLight").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.3f;
        light.transform.rotation = Quaternion.Euler(35, -30, 0); RenderSettings.ambientLight = Color.gray;
        var texture = new RenderTexture(320, 480, 24); camera.targetTexture = texture;
        var sheet = new Texture2D(320 * 5, 480 * 4, TextureFormat.RGB24, false);
        int row = 0;
        foreach (string role in new[] { "Initiator", "Controller", "Sentinel", "Entry" })
        {
            var actor = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ProjectVector/Shared/Characters/Prefabs/{role}/{role}.prefab"));
            foreach (var script in actor.GetComponentsInChildren<MonoBehaviour>(true)) script.enabled = false;
            foreach (var childCamera in actor.GetComponentsInChildren<Camera>(true)) childCamera.enabled = false;
            var model = actor.transform.Find("Model");
            foreach (Transform child in actor.transform) child.gameObject.SetActive(child == model);
            foreach (var renderer in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { renderer.enabled = true; renderer.forceRenderingOff = false; }
            var animator = model.GetComponentInChildren<Animator>();
            var clip = animator.runtimeAnimatorController.animationClips.First(c => c.name.Contains("LongGun_Walk"));
            animator.enabled = false;
            camera.transform.position = new Vector3(2.2f, 1, 3.8f); camera.transform.LookAt(new Vector3(0, 1, 0));
            for (int column = 0; column < 5; column++)
            {
                clip.SampleAnimation(animator.gameObject, clip.length * column / 5f);
                camera.Render(); RenderTexture.active = texture;
                sheet.ReadPixels(new Rect(0, 0, 320, 480), column * 320, (3 - row) * 480);
            }
            UnityEngine.Object.DestroyImmediate(actor); row++;
        }
        sheet.Apply(); File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "VectorWalkContactSheet.png"), sheet.EncodeToPNG());
        RenderTexture.active = null; camera.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(sheet);
        Debug.Log("WALK_RENDER_PASS");
    }
    public static void Run()
    {
        Check(Application.isBatchMode, "isolated batch verification");
        try
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Check(VectorInput.Actions.Length == VectorInput.Defaults.Length && VectorInput.Actions.Length == VectorInput.Labels.Length, "input arrays aligned");
            Check(VectorInput.Defaults[Array.IndexOf(VectorInput.Actions, "Interact")] == "F", "shared interaction defaults to F");
            Check(VectorInput.Actions.Contains("Drop") && VectorSettingsProfile.TryParse(VectorSettingsProfile.Defaults(), out var profile) && profile.ContainsKey("Key.Drop"), "legacy account key schema remains valid");
            var settings = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectVector/Shared/UI/Settings/VectorSettings.prefab");
            Check(!settings.GetComponentsInChildren<VectorSettingRow>(true).Single(r => r.binding && r.key == "Drop").gameObject.activeSelf, "legacy drop control hidden in saved settings prefab");
            var map = new GameObject("Map").AddComponent<MiniMapManager>();
            var hud = new GameObject("HUD", typeof(RectTransform)); var overlay = new GameObject("Overlay", typeof(RectTransform));
            Set(map, "_miniMapHUD", hud.transform); Set(map, "_miniMapOverlay", overlay.transform);
            map.ShowHUDMiniMap(); map.SetStoreSuppressed(true);
            Check(!hud.activeSelf && !overlay.activeSelf, "store hides both maps");
            map.ShowHUDMiniMap(); Check(!hud.activeSelf, "view refresh cannot expose map over store");
            map.SetStoreSuppressed(false); Check(hud.activeSelf && !overlay.activeSelf, "store close restores HUD");
            map.ShowOverlayMiniMap(); map.SetStoreSuppressed(true); map.SetStoreSuppressed(false);
            Check(!hud.activeSelf && overlay.activeSelf, "store close restores expanded map");
            map.HideAllMiniMaps(); map.SetStoreSuppressed(true); map.SetStoreSuppressed(false);
            Check(!hud.activeSelf && !overlay.activeSelf, "hidden map remains hidden after store");
            UnityEngine.Object.DestroyImmediate(map.gameObject); UnityEngine.Object.DestroyImmediate(hud); UnityEngine.Object.DestroyImmediate(overlay);

            var spike = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ProjectVector/Modules/Match/Resources/Prefabs/Spike/DroppedSpike.prefab"));
            var placeholder = spike.GetComponent<MeshRenderer>();
            Check(!placeholder.enabled, "device placeholder authored hidden");
            spike.GetComponentInChildren<DroppedSpikePickup>(true).Init(1, 1);
            Check(!placeholder.enabled && spike.GetComponentsInChildren<Renderer>().Any(r => r.enabled), "device initialization preserves real model without cube");
            UnityEngine.Object.DestroyImmediate(spike);

            var weaponObject = new GameObject("RemoteWeapon");
            var weapon = weaponObject.AddComponent<Weapon>();
            var data = ScriptableObject.CreateInstance<WeaponData>(); data.weaponType = WeaponData.WeaponType.AR;
            Set(weapon, "weaponData", data); weapon.SetADSVisualFromServer(true);
            Check(weapon.IsAiming, "remote ADS reaches weapon presentation");
            weapon.SetADSVisualFromServer(false); Check(!weapon.IsAiming, "remote ADS exit clears presentation");
            UnityEngine.Object.DestroyImmediate(weaponObject); UnityEngine.Object.DestroyImmediate(data);

            foreach (string role in new[] { "Initiator", "Controller", "Sentinel", "Entry" })
            {
                string path = $"Assets/ProjectVector/Shared/Characters/Prefabs/{role}/{role}.prefab";
                var actor = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                var movement = actor.GetComponent<PlayerMovement>(); Call(movement, "Awake");
                actor.GetComponent<PlayerHP>().SetHp(100);
                var inventory = actor.GetComponent<PlayerItem>();
                var held = new GameObject("AimTestWeapon"); held.transform.SetParent(actor.transform);
                var heldWeapon = held.AddComponent<Weapon>();
                Set(heldWeapon, "weaponData", AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/ProjectVector/Shared/Weapons/Assets/AR/AK47/AK47.asset"));
                inventory.Items[0] = heldWeapon; Set(inventory, "currentIndex", 0);
                var eye = actor.GetComponentInChildren<FPSCameraLook>(true);
                eye.transform.localRotation = Quaternion.Euler(30, 0, 0);
                Call(movement, "LateUpdate");
                var chest = (Transform)typeof(PlayerMovement).GetField("aimChest", Flags).GetValue(movement);
                Check(chest != null, role + " resolves authored chest for third-person aim");
                var aimed = chest.localRotation;
                Call(movement, "RestoreAimPose"); Call(movement, "LateUpdate");
                Check(Quaternion.Angle(aimed, chest.localRotation) < .01f, role + " aim offset does not accumulate");
                Call(movement, "RestoreAimPose");
                var actorCamera = actor.GetComponent<PlayerCameraController>().PlayerCamera;
                Check((actorCamera.cullingMask & (1 << LayerMask.NameToLayer("Item"))) != 0, role + " camera renders dropped items");
                inventory.Items[0] = null; Set(inventory, "currentIndex", -1); UnityEngine.Object.DestroyImmediate(held);
                var death = actor.GetComponent<PlayerDeathController>(); Call(death, "Awake");
                death.SetModelVisible(true); death.OnDead();
                var model = actor.transform.Find("Model");
                Check(model != null && !model.GetComponentsInChildren<Renderer>(true).Any(r => r.gameObject.activeInHierarchy && r.enabled && !r.forceRenderingOff && !(r is ParticleSystemRenderer)), role + " death hides body");
                Check(!inventory.IsHeldWeaponVisible, role + " death blocks held weapon visibility");
                var animator = model.GetComponentInChildren<Animator>(true);
                Report.AppendLine($"RIG {role} human={animator.isHuman}, scale={animator.transform.lossyScale}");
                foreach (var clip in animator.runtimeAnimatorController.animationClips.Distinct().Where(c => c.name.Contains("Walk") || c.name.EndsWith("_Forward")))
                {
                    if (!clip.name.Contains("Crouch") && !clip.name.Contains("Coruch")) Check(clip.length >= .719f, role + " walking cadence reduced: " + clip.name);
                    var bindings = AnimationUtility.GetCurveBindings(clip);
                    Report.AppendLine($"WALK {role} {AssetDatabase.GetAssetPath(clip)} length={clip.length:F3}");
                    foreach (var binding in bindings.Where(b => b.propertyName.Contains("Upper Leg Front") || b.propertyName.Contains("Leg Stretch")))
                    {
                        var curve = AnimationUtility.GetEditorCurve(clip, binding);
                        Report.AppendLine($"  {binding.propertyName}: {curve.keys.Min(k => k.value):F3}..{curve.keys.Max(k => k.value):F3}");
                    }
                }
                UnityEngine.Object.DestroyImmediate(actor);
            }

            EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Match/Scenes/Game_TestVersion.unity");
            var spawner = UnityEngine.Object.FindFirstObjectByType<WeaponDropSpawner>(); Call(spawner, "Awake");
            var weapons = (WeaponData[])typeof(WeaponDropSpawner).GetField("weaponDatas", Flags).GetValue(spawner);
            foreach (var entry in weapons.Where(d => d != null))
            {
                var drop = spawner.SpawnDroppedWeapon((uint)(entry.weaponId + 100), entry.weaponId, 5, 20, 0, Vector3.up * 10, Vector3.forward);
                Check(drop && drop.GetComponentsInChildren<Renderer>().Any(r => r.enabled), entry.name + " drop has visible model");
                var rb = drop.GetComponent<Rigidbody>();
                Check(rb && drop.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger), entry.name + " drop has solid collider");
                Check(!Physics.GetIgnoreLayerCollision(drop.layer, 3) && !Physics.GetIgnoreLayerCollision(drop.layer, 0), entry.name + " collides with map ground");
                Report.AppendLine($"DROP {entry.name} layer={drop.layer} mass={rb.mass} velocity={rb.linearVelocity} collision={rb.collisionDetectionMode}");
                UnityEngine.Object.DestroyImmediate(drop);
            }
            EditorSceneManager.OpenScene("Assets/ProjectVector/Modules/Results/Scenes/Result.unity");
            var stage = UnityEngine.Object.FindFirstObjectByType<ResultCharacterStage>();
            Check(stage && stage.transform.position.magnitude < 200, "result stage close enough for stable skeleton precision");
            for (int i = 0; i < stage.models.Length; i++)
            {
                stage.Select(i, true); Check(stage.models.Count(m => m.activeSelf) == 1, "result selects only character " + i);
                stage.animators[i].Update(.1f);
            }
            MultiplayerMotionVerification.Run();
            VectorAccountSettingsVerification.Run();
            Report.AppendLine("PASS account settings roundtrip and legacy profile regression suite");
            Report.AppendLine("ALL CHECKS PASSED");
        }
        finally
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "VectorGameplayFeedbackVerification.txt"), Report.ToString());
            Debug.Log(Report.ToString());
        }
    }
}
#endif
