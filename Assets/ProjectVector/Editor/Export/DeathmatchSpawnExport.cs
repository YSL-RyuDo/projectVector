#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DeathmatchSpawnExport
{
    public static void Run()
    {
        if (!Application.isBatchMode) throw new Exception("Batch only");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var output = new StringBuilder("// Generated from MapInfo.deathmatchSpawnPoints by DeathmatchSpawnExport.\n#pragma once\nnamespace DeathmatchSpawns {\nstruct Spawn { const char* map; float x,y,z,yaw; };\ninline constexpr Spawn points[]={\n");
        var report = new StringBuilder();
        int maps = 0;
        string F(float value) => value.ToString("0.0########", CultureInfo.InvariantCulture) + "f";
        foreach (string map in new[] { "TestMap", "Desert", "Construction", "City" })
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/ProjectVector/Shared/Maps/Prefabs/{map}.prefab"));
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var info = root.GetComponent<MapInfo>(); info.SetBarriersActive(false); Physics.SyncTransforms();
            var valid = new List<(Vector3 position, float yaw)>();
            foreach (var point in info.deathmatchSpawnPoints ?? Array.Empty<Transform>())
            {
                if (!point) continue;
                var p = point.position;
                // Ground the capsule on authored geometry, excluding trigger volumes.
                var hits = Physics.RaycastAll(p + Vector3.up * 2, Vector3.down, 5, ~0, QueryTriggerInteraction.Ignore);
                var floor = hits.Where(h => h.normal.y >= .65f).OrderBy(h => Mathf.Abs(h.point.y - p.y)).FirstOrDefault();
                if (!floor.collider) { report.AppendLine($"{map}/{point.name}: no floor"); continue; }
                p.y = floor.point.y + .05f;
                if (Physics.CheckCapsule(p + Vector3.up * .4f, p + Vector3.up * 1.6f, .32f, ~0, QueryTriggerInteraction.Ignore))
                { report.AppendLine($"{map}/{point.name}: capsule obstructed"); continue; }
                if (valid.Any(v => Vector3.Distance(v.position,p)<1.2f))
                { report.AppendLine($"{map}/{point.name}: duplicate/overlapping spawn"); continue; }
                valid.Add((p, point.eulerAngles.y));
            }
            // Six players cannot occupy more than five of these separated candidates.
            if (valid.Count >= 6)
            {
                ++maps;
                foreach (var p in valid) output.AppendLine($"{{\"{map}\",{F(p.position.x)},{F(p.position.y)},{F(p.position.z)},{F(p.yaw)}}},");
                report.AppendLine($"SUPPORTED {map}: {valid.Count} validated spawns");
            }
            else report.AppendLine($"EXCLUDED {map}: {valid.Count} validated spawns (requires 6)");
            UnityEngine.Object.DestroyImmediate(root);
        }
        if (maps == 0) throw new Exception("No validated deathmatch maps: " + report);
        output.Append("};\n}\n");
        File.WriteAllText(Path.Combine(Path.GetTempPath(),"VectorDeathmatchSpawns.generated.h"), output.ToString());
        File.WriteAllText(Path.Combine(Path.GetTempPath(),"VectorDeathmatchSpawns.txt"),report.ToString());
        Debug.Log("DEATHMATCH_SPAWN_EXPORT_PASS\n" + report);
    }
}
#endif
