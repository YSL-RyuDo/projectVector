#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class EquipmentColorProof
{
    public static void Render()
    {
        var output = Environment.GetEnvironmentVariable("VECTOR_ART_QA");
        if (!Application.isBatchMode || string.IsNullOrEmpty(output)) throw new InvalidOperationException();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var pass = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ProjectVector/Editor/Authoring/EquipmentPortrait.shader");
        var silver = new Material(pass);
        var cam = new GameObject("Comparison").AddComponent<Camera>();
        cam.enabled = false;
        cam.orthographic = true;
        cam.orthographicSize = .55f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(.085f,.124f,.16f);
        cam.transform.position = Vector3.back * 6;
        cam.allowHDR = false;
        var light = new GameObject("Key").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(35,25,0);
        light.intensity = 1.25f;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.gray;
        var rt = RenderTexture.GetTemporary(1320,440,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,4);
        var tex = new Texture2D(1320,440,TextureFormat.RGB24,false);
        var prev = RenderTexture.active;
        try
        {
            cam.targetTexture = rt;
            cam.aspect = 3f;
            for(int col=0;col<3;col++)
            for(int row=0;row<2;row++)
            {
                string id = row==0 ? "AK47" : "M416";
                int skin = col==2 ? (row==0 ? 3 : 2) : 0;
                var model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    $"Assets/ProjectVector/Shared/Weapons/Assets/AR/{id}/{skin}/{id}_{skin}_Body.prefab"));
                model.transform.rotation = Quaternion.Euler(0,-90,0) * model.transform.rotation;
                var parts = model.GetComponentsInChildren<MeshRenderer>().Where(p=>p.enabled).ToArray();
                var bounds = parts.First().bounds;
                foreach(var part in parts)
                {
                    if (col==0) part.sharedMaterials = Enumerable.Repeat(silver,part.sharedMaterials.Length).ToArray();
                    bounds.Encapsulate(part.bounds);
                }
                var scale = Mathf.Min(.94f/bounds.size.x, .435f/bounds.size.y);
                model.transform.localScale *= scale;
                model.transform.position = new Vector3((col-1)*1.1f,.275f-row*.55f,0) - (bounds.center-model.transform.position)*scale;
            }
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0,0,1320,440),0,0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(output,"color-proof.png"),tex.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture = null;
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(silver);
        }
        EquipmentPortraitVerification.Run();
    }
}
#endif
