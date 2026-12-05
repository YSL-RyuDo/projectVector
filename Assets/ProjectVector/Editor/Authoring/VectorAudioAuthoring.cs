#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using Object=UnityEngine.Object;

public static class VectorAudioAuthoring
{
    const string MixerPath="Assets/ProjectVector/Shared/Audio/Resources/VectorAudio.mixer";
    const string SettingsPath="Assets/ProjectVector/Shared/UI/Settings/VectorSettings.prefab";
    static readonly BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    public static void BuildPlaytest() { Run();DeathmatchIntegrationVerification.Run();DeathmatchIntegrationVerification.BuildPlaytest(); }
    public static void BuildRelease() { Run();DeathmatchIntegrationVerification.Build(); }
    public static void VerifyRelease()
    {
        if(!Application.isBatchMode)throw new Exception("Explicit editor batch only");
        var mixer=AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        foreach(var path in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/ProjectVector"}).Select(AssetDatabase.GUIDToAssetPath))
            VerifyRoutes(AssetDatabase.LoadAssetAtPath<GameObject>(path),mixer);
        foreach(var path in AssetDatabase.FindAssets("t:Scene",new[]{"Assets/ProjectVector"}).Select(AssetDatabase.GUIDToAssetPath))
        {
            if(!File.ReadAllText(path).Contains("--- !u!82 "))continue;
            foreach(var root in EditorSceneManager.OpenScene(path).GetRootGameObjects())VerifyRoutes(root,mixer);
        }
        Debug.Log("VECTOR_AUDIO_SERIALIZED_PASS: prefab/scene routes, practice guns and skill sources");
        DeathmatchIntegrationVerification.Build();
    }
    static void VerifyRoutes(GameObject root,AudioMixer mixer)
    {
        foreach(var source in root.GetComponentsInChildren<AudioSource>(true))
        {
            if(!source.outputAudioMixerGroup || source.outputAudioMixerGroup.audioMixer!=mixer)
                throw new Exception("Missing audio bus: "+root.name+"/"+source.name);
            if(new[]{"PulseAudio","ConfirmedAudio","SwampThrowSound","DecoyThrowSound","EntrySkillAudio"}.Contains(source.name)
                && source.outputAudioMixerGroup.name!="SkillVolume")throw new Exception("Skill routed to wrong bus: "+source.name);
        }
        foreach(var practice in root.GetComponentsInChildren<PracticeWeaponInput>(true))
            if(practice.sound && practice.sound.outputAudioMixerGroup.name!="WeaponVolume")throw new Exception("Practice weapon bus");
    }
    public static void Run()
    {
        if(!Application.isBatchMode)throw new Exception("Explicit editor batch only");
        var mixer=AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
        if(!mixer)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(MixerPath));AssetDatabase.Refresh();
            var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("UnityEditor.Audio.AudioMixerController")).First(t=>t!=null);
            mixer=(AudioMixer)type.GetMethod("CreateMixerControllerAtPath",Flags).Invoke(null,new object[]{MixerPath});
            var master=type.GetProperty("masterGroup",Flags).GetValue(mixer);
            var property=type.GetProperty("exposedParameters",Flags);var element=property.PropertyType.GetElementType();
            var exposed=Array.CreateInstance(element,VectorAudio.Keys.Length);
            for(int i=0;i<VectorAudio.Keys.Length;i++)
            {
                var group=type.GetMethod("CreateNewGroup",Flags).Invoke(mixer,new object[]{VectorAudio.Keys[i],false});
                type.GetMethod("AddChildToParent",Flags).Invoke(mixer,new[]{group,master});
                var parameter=Activator.CreateInstance(element);
                element.GetField("name",Flags).SetValue(parameter,VectorAudio.Keys[i]);
                element.GetField("guid",Flags).SetValue(parameter,group.GetType().GetMethod("GetGUIDForVolume",Flags).Invoke(group,null));
                exposed.SetValue(parameter,i);
            }
            property.SetValue(mixer,exposed);EditorUtility.SetDirty(mixer);AssetDatabase.SaveAssets();
        }
        var settings=PrefabUtility.LoadPrefabContents(SettingsPath);
        try
        {
            var panel=settings.GetComponent<VectorSettingsPanel>();
            var audio=settings.GetComponent<VectorAudio>()??settings.AddComponent<VectorAudio>();audio.mixer=mixer;
            var template=panel.rows.Single(r=>r.key=="MasterVolume");var parent=(RectTransform)template.transform.parent;
            var existing=panel.rows.Select(r=>r.key).ToHashSet();var added=VectorAudio.Keys.Where(k=>!existing.Contains(k)).ToArray();
            float y=((RectTransform)template.transform).anchoredPosition.y;
            foreach(RectTransform child in parent)if(child.anchoredPosition.y<y)child.anchoredPosition+=Vector2.down*(76*added.Length);
            var rows=panel.rows.ToList();
            for(int i=0;i<added.Length;i++)
            {
                var row=Object.Instantiate(template,parent);row.name=added[i];row.key=added[i];row.title.text=VectorSettingsData.Find(added[i]).title;
                ((RectTransform)row.transform).anchoredPosition=((RectTransform)template.transform).anchoredPosition+Vector2.down*76*(i+1);rows.Add(row);
            }
            parent.sizeDelta+=Vector2.up*(76*added.Length);panel.rows=rows.ToArray();
            PrefabUtility.SaveAsPrefabAsset(settings,SettingsPath);
        }finally{PrefabUtility.UnloadPrefabContents(settings);}
        int sources=0;
        foreach(var path in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/ProjectVector"}).Select(AssetDatabase.GUIDToAssetPath))
        {
            if(!File.ReadAllText(path).Contains("--- !u!82 "))continue;
            var root=PrefabUtility.LoadPrefabContents(path);
            try{if(Route(root,path,mixer,ref sources))PrefabUtility.SaveAsPrefabAsset(root,path);}finally{PrefabUtility.UnloadPrefabContents(root);}
        }
        foreach(var path in AssetDatabase.FindAssets("t:Scene",new[]{"Assets/ProjectVector"}).Select(AssetDatabase.GUIDToAssetPath))
        {
            if(!File.ReadAllText(path).Contains("--- !u!82 "))continue;
            var scene=EditorSceneManager.OpenScene(path);bool changed=false;
            foreach(var root in scene.GetRootGameObjects())changed|=Route(root,path,mixer,ref sources);
            if(changed){EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);}
        }
        AssetDatabase.SaveAssets();
        var defaults=VectorSettingsProfile.Defaults();var legacy=string.Join("\n",defaults.Split('\n').Where(l=>!VectorAudio.Keys.Any(k=>l.StartsWith(k+"="))));
        if(!VectorSettingsProfile.TryParse(legacy,out var migrated)||VectorAudio.Keys.Any(k=>migrated[k]!="100"))throw new Exception("Legacy audio profile migration");
        if(VectorSettingsProfile.TryParse(defaults.Replace("SkillVolume=100","SkillVolume=101"),out _))throw new Exception("Invalid audio gain accepted");
        if(ProjectVector.Core.SceneCatalog.CanShowVoice("Game_TestVersion",true,true,false,false,true)||!ProjectVector.Core.SceneCatalog.CanShowVoice("Game_TestVersion",true,true,false,false,false)||!ProjectVector.Core.SceneCatalog.CanShowVoice("Lobby",true,false,true,false,true))throw new Exception("Voice context regression");
        File.WriteAllText(Path.Combine(Path.GetTempPath(),"VectorAudioProfile.txt"),defaults.Replace("CrossGap=4\n","CrossGap=12\n").Replace("Key.Reload=R\n","Key.Reload=T\n"));
        Debug.Log("VECTOR_AUDIO_AUTHOR_PASS: "+sources+" source routes, five saved sliders, legacy profile defaults, normal/FFA voice visibility");
    }
    static bool Route(GameObject root,string path,AudioMixer mixer,ref int count)
    {
        bool changed=false;
        foreach(var source in root.GetComponentsInChildren<AudioSource>(true))
        {
            var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(source);
            string origin=original?AssetDatabase.GetAssetPath(original):path;
            string key=origin.Contains("/Characters/")?"SkillVolume":origin.Contains("/Weapons/")?"WeaponVolume":origin.Contains("/Ping/")?"InterfaceVolume":"EffectsVolume";
            if(original && original.outputAudioMixerGroup && original.outputAudioMixerGroup.audioMixer==mixer)
                key=original.outputAudioMixerGroup.name;
            foreach(var script in source.GetComponentsInParent<MonoBehaviour>(true).Where(x=>x))
            {
                string code=AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(script));
                if(key=="EffectsVolume" && code.Contains("/Characters/"))key="SkillVolume";
                if(code.Contains("/Ping/"))key="InterfaceVolume";
                if(script is PracticeWeaponInput practice && practice.sound==source)key="WeaponVolume";
            }
            if(source.GetComponentInParent<Weapon>())key="WeaponVolume";
            foreach(var foot in root.GetComponentsInChildren<FootstepManager>(true))
                if((new SerializedObject(foot).FindProperty("_audioSource").objectReferenceValue as AudioSource ?? foot.GetComponent<AudioSource>())==source)key="FootstepVolume";
            var group=mixer.FindMatchingGroups(key).Single();count++;
            if(source.outputAudioMixerGroup==group)continue;
            source.outputAudioMixerGroup=group;EditorUtility.SetDirty(source);PrefabUtility.RecordPrefabInstancePropertyModifications(source);changed=true;
            Debug.Log("AUDIO_ROUTE "+path+" / "+source.name+" => "+key);
        }
        return changed;
    }
}
#endif
