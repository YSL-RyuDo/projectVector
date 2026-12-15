#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class TestMapLightingVerification
{
    const string Root = "Assets/ProjectVector/";
    static readonly string Output = Path.Combine(Path.GetTempPath(), "VectorShowcaseChecks");

    public static void Rebuild()
    {
        TestMapFacilityAuthoring.Run();
        Run();
    }

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch only");
        Directory.CreateDirectory(Output);
        EditorSceneManager.OpenScene(Root + "Modules/Match/Scenes/Game_TestVersion.unity");
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Shared/Characters/Prefabs/Entry/Entry.prefab");
        var original = source.GetComponentsInChildren<Camera>(true).First(c => c.clearFlags == CameraClearFlags.Skybox);
        var cam = new GameObject("Test map verification").AddComponent<Camera>();
        cam.CopyFrom(original);
        cam.enabled = false;
        cam.cullingMask &= ~(1 << LayerMask.NameToLayer("UI"));
        var originalSky = RenderSettings.skybox;
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var manager = Object.FindFirstObjectByType<MatchManager>(FindObjectsInactive.Include);
        var spawn = typeof(MatchManager).GetMethod("SpawnMapIfNeeded", flags);
        var spawned = typeof(MatchManager).GetField("spawnedMap", flags);
        spawn.Invoke(manager, new object[] { "TestMap" });
        var map = (GameObject)spawned.GetValue(manager);
        var info = map.GetComponent<MapInfo>();
        info.SetBarriersActive(false);
        var facility = map.transform.Find("Alpine Facility");
        if (!facility || facility.GetComponentsInChildren<Collider>(true).Length != 0)
            throw new Exception("Missing or collidable scenery");
        var markers = map.GetComponentsInChildren<SpriteRenderer>(true).Where(s =>
            s.name.StartsWith("ASite") || s.name.StartsWith("BSite")).ToArray();
        if (markers.Length != 15 || markers.Any(s => s.enabled) || !facility.Find("Route markers"))
            throw new Exception("Route marker count or visibility changed");
        if (info.attackSpawnPoints.Length != 3 || info.defendSpawnPoints.Length != 3 || info.deathmatchSpawnPoints.Length != 12)
            throw new Exception("Spawn layout changed");
        foreach (string material in new[] {"CeramicWall","BlueCover","StoneDeck"})
        {
            var panel = AssetDatabase.LoadAssetAtPath<Material>(Root + "Shared/Maps/Art/TestMap/" + material + ".mat");
            var shade = panel.GetTexture("_RangeSun");
            if (!shade || shade.name != "RangeSun" || !panel.shader.isSupported)
                throw new Exception("Missing shadow texture or shader on " + material);
        }
        Debug.Log("RANGE markers=15, non-colliding scenery, spawns=3+3+12, shadows bound");
        if (RenderSettings.skybox == originalSky) throw new Exception("Map activation did not set sky");
        var restore = typeof(MapInfo).GetMethod("RestoreMatchSky", flags);
        restore.Invoke(info, null);
        map.SetActive(false);
        spawn.Invoke(manager, new object[] { "TestMap" });
        spawn.Invoke(manager, new object[] { "TestMap" });
        if (!RenderSettings.skybox || RenderSettings.skybox == originalSky || !RenderSettings.skybox.shader.isSupported)
            throw new Exception("TestMap sky missing");
        foreach (var renderer in map.GetComponentsInChildren<MeshRenderer>())
            if (renderer.sharedMaterial && renderer.sharedMaterial.shader.name.Contains("Error"))
                throw new Exception("Shader error on " + renderer.name);
        Debug.Log($"ENV camera {cam.fieldOfView} sky={RenderSettings.skybox} light={Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Length}");
        foreach(var group in map.GetComponentsInChildren<MeshRenderer>().GroupBy(x=>x.sharedMaterial))
            Debug.Log($"ENV mat {group.Key} renderers={group.Count()}");
        var rt = RenderTexture.GetTemporary(1920,1080,24);
        var old = RenderTexture.active;
        var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        try
        {
            cam.targetTexture = rt;
            void Shot(Transform point, string name, Vector3? target = null)
            {
                cam.transform.SetPositionAndRotation(point.position + Vector3.up*1.6f, point.rotation);
                if (target.HasValue) cam.transform.LookAt(target.Value);
                cam.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(Output,"TestMap-after-"+name+".png"), image.EncodeToPNG());
                Debug.Log($"ENV {name} {cam.transform.position} forward={cam.transform.forward}");
            }
            Shot(info.attackSpawnPoints[0], "attack");
            Shot(info.defendSpawnPoints[0], "defense");
            Shot(info.deathmatchSpawnPoints[4], "dm");
            Shot(info.deathmatchSpawnPoints[1], "site-a");
            Shot(info.deathmatchSpawnPoints[3], "site-b");
            Shot(info.deathmatchSpawnPoints[0], "center");
            Shot(info.deathmatchSpawnPoints[3], "b-wall", new Vector3(18,2,33));
            Shot(info.deathmatchSpawnPoints[8], "a-approach", new Vector3(16,3,-39));
        }
        finally
        {
            cam.targetTexture = null;
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image);
            Object.DestroyImmediate(cam.gameObject);
            // In edit mode OnDisable is not dispatched automatically.
            restore.Invoke(info, null);
            Object.DestroyImmediate(map);
        }
        if (RenderSettings.skybox != originalSky) throw new Exception("Original sky was not restored");
        foreach (string other in new[] { "City", "Desert", "Construction" })
        {
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Shared/Maps/Prefabs/" + other + ".prefab"));
            instance.GetComponent<MapInfo>().ApplyMatchSky();
            if (RenderSettings.skybox != originalSky) throw new Exception("Sky leaked into " + other);
            Object.DestroyImmediate(instance);
        }
        Debug.Log("ENV COMPLETE: spawn, reactivation, restore, other maps");
        ShowcaseVerification.Run();
    }
}
#endif
