using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Presentation only: the server has already persisted every result before Play is called.
public sealed class GachaManager : MonoBehaviour
{
    public enum Phase { Idle, Prepare, Warp, RingHits, Materialize, Summary }
    public Phase CurrentPhase { get; private set; }
    public bool IsPlaying => routine != null;
    private Coroutine routine;
    [Header("Saved sequence UI — editable in Lobby hierarchy")]
    public GameObject overlay;
    public TMP_Text label;
    public Image flash, glitch;
    public Image revealBackdrop;
    public VectorShopPreview revealPreview;
    public AudioSource revealSound;
    public AudioClip[] gradeChimes;
    public AudioClip inspect, transit, intake, rareReveal;
    float nextInspect;

    public void PreviewSound()
    {
        if (IsPlaying || Time.unscaledTime < nextInspect) return;
        nextInspect = Time.unscaledTime + .12f;
        Cue(inspect,.16f);
    }
    public ShopStageGraphic spotlight;
    public TMP_Text mythGrade, mythCategory;
    public VectorShopPreview weaponStage;
    public TMP_Text weaponGrade, weaponTitle, weaponStatus, mythStatus, positionLabel;
    public Button showAll;
    public int Position { get; private set; }
    public bool Multiple { get; private set; }
    public VectorShopPreview CurrentPreview => weaponStage && weaponStage.isActiveAndEnabled ? weaponStage : revealPreview;
    public TMP_Text CurrentTitle => CurrentPreview == weaponStage ? weaponTitle : label;
    private bool skipAll;
    void Cue(AudioClip clip,float gain)
    {
        if(!revealSound || !clip)return;
        VectorAudio.Route(revealSound,"InterfaceVolume");
        revealSound.PlayOneShot(clip,gain);
    }
    private GameObject stage;
    private RenderTexture texture;
    private Material lineMaterial;
    private Action onComplete;
    private Camera output;
    private CinemachineCamera virtualCamera;
    private readonly List<LineRenderer> rewardCells = new();
    private readonly HashSet<int> litCells = new();
    public int ActivatedCellCount => litCells.Count;
    private ParticleSystem speedParticles;
    private VolumeProfile postProfile;
    private bool savedFog, fogOverridden;
    private readonly List<LineRenderer> tunnel = new();
    private bool completionInvoked;
    private bool skipIntro, advanceRequested;
    public bool AwaitingAdvance { get; private set; }
    public int RevealedMythCount { get; private set; }

    public void Play(IReadOnlyList<VectorShopReward> rewards, IReadOnlyList<VectorShopItem> items, Func<VectorShopItem, GameObject> model, Action complete)
    {
        if (IsPlaying || rewards == null || rewards.Count == 0) return;
        if (overlay == null || label == null || flash == null || glitch == null || revealPreview == null)
        { Debug.LogError("[SHOP] Sequence UI must be assigned in the saved scene."); complete?.Invoke(); return; }
        onComplete = complete;
        completionInvoked = false;
        skipIntro = advanceRequested = skipAll = false;
        Multiple = rewards.Count > 1;
        Position = 0;
        AwaitingAdvance = false;
        RevealedMythCount = 0;
        routine = StartCoroutine(Run(rewards, items, model));
    }
    public void Skip()
    {
        if (routine == null) return;
        if (CurrentPhase == Phase.Summary) return;
        if (CurrentPhase == Phase.Materialize) { if (AwaitingAdvance) advanceRequested = true; return; }
        skipIntro = true;
        if (revealSound) revealSound.Stop();
    }
    public void ShowAll()
    {
        if (!Multiple || !IsPlaying || CurrentPhase == Phase.Summary) return;
        skipAll = skipIntro = true;
        if (revealSound) revealSound.Stop();
    }
    public void Dismiss()
    {
        if (routine != null) StopCoroutine(routine);
        Finish();
    }
    private void OnDisable() => Dismiss();
    private void OnDestroy() => Cleanup();
    private IEnumerator Run(IReadOnlyList<VectorShopReward> rewards, IReadOnlyList<VectorShopItem> items, Func<VectorShopItem, GameObject> model)
    {
        if (revealSound) revealSound.Stop();
        CreateStage();
        SetAdvanceButton(Multiple ? "연출 건너뛰기" : "건너뛰기  ESC", true);
        showAll.gameObject.SetActive(Multiple);
        positionLabel.gameObject.SetActive(false);
        weaponStage.studio.gameObject.SetActive(false);
        CurrentPhase = Phase.Prepare;
        label.text = "";
        yield return Animate(.35f, _ => { });
        CurrentPhase = Phase.Warp;
        if (!skipIntro) Cue(transit,.32f);
        yield return Animate(2.0f, t =>
        {
            virtualCamera.transform.localPosition = new Vector3(0, 0, Mathf.SmoothStep(0, 32, t));
            virtualCamera.Lens.FieldOfView = Mathf.Lerp(52, 78, t);
            virtualCamera.InternalUpdateCameraState(Vector3.up, Time.unscaledDeltaTime);
            output.transform.SetPositionAndRotation(virtualCamera.State.GetFinalPosition(), virtualCamera.State.GetFinalOrientation());
            output.fieldOfView = virtualCamera.State.Lens.FieldOfView;
        });
        CurrentPhase = Phase.RingHits;
        if(speedParticles!=null) speedParticles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        yield return Animate(.35f, t => output.fieldOfView = Mathf.Lerp(78, 54, t));
        float hitSpeed = Multiple ? .24f : 1f;
        foreach (var reward in rewards)
        {
            if (skipIntro) break;
            var item = items.FirstOrDefault(i => i.id == reward.item); if (item == null) continue;
            Color color = VectorShopPanel.GradeColors[item.grade];
            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere); orb.name = "RewardOrb";
            orb.transform.SetParent(stage.transform, false); orb.layer = 31;
            Destroy(orb.GetComponent<Collider>());
            orb.GetComponent<Renderer>().sharedMaterial = lineMaterial;
            var properties = new MaterialPropertyBlock(); properties.SetColor("_BaseColor", color * 2);
            orb.GetComponent<Renderer>().SetPropertyBlock(properties);
            var from = new Vector3(0, 0, 95);
            int cell = NextCell(item.grade);
            var target = CellHitPoint(cell);
            var trail=orb.AddComponent<TrailRenderer>(); trail.sharedMaterial=lineMaterial;trail.time=.22f;trail.startWidth=.09f;trail.endWidth=0;trail.startColor=color;trail.endColor=new Color(color.r,color.g,color.b,0);
            yield return Animate(.52f * hitSpeed, t => { orb.transform.localPosition = Vector3.Lerp(from, target, t * t); orb.transform.localScale = Vector3.one * Mathf.Lerp(.12f, .28f, t); });
            Burst(target, color);
            if(!Multiple && !skipIntro && gradeChimes!=null && (uint)item.grade<gradeChimes.Length)
                Cue(gradeChimes[item.grade],.25f);
            litCells.Add(cell);
            var hitCell = rewardCells[cell];
            hitCell.startColor = hitCell.endColor = color;
            Destroy(orb);
            if (!Multiple && item.grade == 0) yield return Flash(color);
            yield return Animate(.18f * hitSpeed, t => hitCell.widthMultiplier = Mathf.Lerp(.54f, .42f, t));
        }
        output.enabled = false;
        // Keep packet order, including duplicate drops. A single ordinary item already has a 3D receipt.
        for (int i = 0; i < rewards.Count && !skipAll; ++i)
        {
            var reward = rewards[i];
            var item = items.FirstOrDefault(x => x.id == reward.item);
            if (item == null || (!Multiple && item.grade != 0)) continue;
            Position = i + 1;
            CurrentPhase = Phase.Materialize;
            advanceRequested = AwaitingAdvance = false;
            positionLabel.gameObject.SetActive(Multiple);
            positionLabel.text = $"{Position:00}   /   {rewards.Count:00}";
            SetAdvanceButton("",false);
            bool outfit = item.OutfitId >= 0 && item.skin >= 1 && item.skin <= 4;
            revealBackdrop.gameObject.SetActive(outfit);
            revealPreview.gameObject.SetActive(outfit);
            weaponStage.studio.gameObject.SetActive(!outfit);
            if (item.grade == 0) ++RevealedMythCount;
            if (outfit)
            {
                int index = OutfitPalette.Index(item.OutfitId,item.skin);
                spotlight.Prepare(item.OutfitId,OutfitPalette.Swatches[index],true);
                revealPreview.Show(model(item),item.OutfitId,item.skin);
                label.text = OutfitPalette.Names[index];
                mythGrade.text = "신화   /   MYTHIC";
                mythCategory.text = OutfitPalette.Heroes[item.OutfitId] + "    ·    의상 색상 스킨";
                mythStatus.text = reward.StatusText;
                Cue(intake,.31f);
                bool chimed = false;
                yield return revealPreview.Reveal(2.35f,true,t =>
                {
                    spotlight.Focus(t);
                    mythGrade.alpha = Mathf.InverseLerp(.32f,.5f,t);
                    label.alpha = Mathf.InverseLerp(.44f,.64f,t);
                    mythStatus.alpha = mythCategory.alpha = Mathf.InverseLerp(.54f,.72f,t);
                    if (!chimed && t >= .29f) { Cue(rareReveal,.49f); chimed = true; }
                }, () => skipAll);
            }
            else
            {
                bool myth = item.grade == 0;
                var color = VectorShopPanel.GradeColors[item.grade];
                weaponGrade.text = myth ? "신화    /    MYTHIC" : item.GradeName + "    /    무기 스킨";
                weaponGrade.color = color;
                weaponStatus.color = reward.duplicate ? Color.white : color;
                weaponTitle.text = item.DisplayName;
                weaponStatus.text = reward.StatusText;
                weaponStage.PresentReceipt(model(item),color,myth);
                if (myth) Cue(intake,.31f);
                else if (gradeChimes != null && (uint)item.grade < gradeChimes.Length) Cue(gradeChimes[item.grade],.25f);
                bool chimed = false;
                for (float t = 0; !skipAll; t += (Time.captureDeltaTime > 0 ? Time.captureDeltaTime : Time.unscaledDeltaTime))
                {
                    float progress = t / (myth ? VectorShopPreview.MythDuration : .76f);
                    weaponGrade.alpha = Mathf.InverseLerp(0,.23f,progress);
                    weaponTitle.alpha = Mathf.InverseLerp(.24f,.48f,progress);
                    weaponStatus.alpha = Mathf.InverseLerp(.36f,.60f,progress);
                    if (myth && !chimed && progress >= .29f) { Cue(rareReveal,.49f); chimed = true; }
                    if (progress >= 1) break;
                    yield return null;
                }
            }
            if (skipAll) break;
            AwaitingAdvance = true;
            SetAdvanceButton(!Multiple ? "확인  ESC" : Position == rewards.Count ? "결과 보기" : "다음", true);
            yield return new WaitUntil(() => advanceRequested || skipAll);
            AwaitingAdvance = false;
        }
        // The single mythic reveal already displays the item and its acquisition/refund status.
        if (!Multiple && RevealedMythCount == 1)
        {
            Finish();
            InvokeComplete();
            yield break;
        }
        // The result screen owns its own preview. Release the tunnel camera and effects now.
        Cleanup();
        CurrentPhase = Phase.Summary;
        SetAdvanceButton("결과 확인", false);
        InvokeComplete();
        // Keep transactions locked until the result is acknowledged.
        yield return new WaitUntil(() => false);
    }
    private void SetAdvanceButton(string text, bool interactable)
    {
        var button = overlay.transform.Find("SkipButton")?.GetComponent<Button>();
        if (button == null) return;
        button.gameObject.SetActive(interactable);
        button.interactable = interactable;
        var caption = button.GetComponentInChildren<TMP_Text>(true);
        if (caption != null) caption.text = text;
    }
    private IEnumerator Animate(float duration, Action<float> update)
    {
        for (float t = 0; t < duration && !skipIntro;)
        {
            update(Mathf.Clamp01(t / duration));
            yield return null;
            t += Time.captureDeltaTime > 0 ? Time.captureDeltaTime : Time.unscaledDeltaTime;
        }
        update(1);
    }
    private IEnumerator Flash(Color color)
    {
        flash.gameObject.SetActive(true);
        yield return Animate(.24f, t =>
        {
            flash.color = new Color(1, .97f, .88f, (1 - t) * .10f);
            float y = .2f + .6f * t;
            glitch.rectTransform.anchorMin = new Vector2(0, y);
            glitch.rectTransform.anchorMax = new Vector2(1, y + .025f);
            glitch.color = Color.clear;
        });
        flash.gameObject.SetActive(false);
    }
    private void CreateStage()
    {
        overlay.SetActive(true); revealPreview.gameObject.SetActive(false); flash.gameObject.SetActive(false); label.color = Color.white;
        if(revealBackdrop!=null) revealBackdrop.gameObject.SetActive(false);
        stage = new GameObject("GachaPresentationStage"); stage.transform.position = new Vector3(20000, 20000, 20000);
        stage.AddComponent<VectorGachaChamber>().Build();
        var cameraObject = new GameObject("GachaCamera", typeof(Camera)); cameraObject.transform.SetParent(stage.transform, false);
        output = cameraObject.GetComponent<Camera>(); output.clearFlags = CameraClearFlags.SolidColor; output.backgroundColor = new Color(.55f, .61f, .70f); output.cullingMask = 1 << 31; output.farClipPlane = 160;
        RenderPipelineManager.beginCameraRendering += BeginPresentationCamera;
        RenderPipelineManager.endCameraRendering += EndPresentationCamera;
        texture = new RenderTexture(1920, 1080, 24, RenderTextureFormat.DefaultHDR); output.allowHDR=true; output.targetTexture = texture; overlay.GetComponent<RawImage>().texture = texture;
        var cameraData=output.GetUniversalAdditionalCameraData();cameraData.renderPostProcessing=true;cameraData.volumeLayerMask=1<<31;cameraData.volumeTrigger=output.transform;cameraData.antialiasing=AntialiasingMode.FastApproximateAntialiasing;
        var volumeObject=new GameObject("LocalChamberPost");volumeObject.layer=31;volumeObject.transform.SetParent(stage.transform,false);
        var bounds=volumeObject.AddComponent<BoxCollider>();bounds.isTrigger=true;bounds.size=Vector3.one*300;
        var volume=volumeObject.AddComponent<Volume>();volume.isGlobal=false;volume.blendDistance=0;volume.priority=5;
        postProfile=ScriptableObject.CreateInstance<VolumeProfile>();volume.sharedProfile=postProfile;
        var bloom=postProfile.Add<Bloom>();bloom.threshold.Override(1);bloom.intensity.Override(.3f);bloom.scatter.Override(.55f);
        var vcamObject = new GameObject("GachaCinemachineRig"); vcamObject.SetActive(false); vcamObject.transform.SetParent(stage.transform, false);
        virtualCamera = vcamObject.AddComponent<CinemachineCamera>(); virtualCamera.enabled = false;
        // Manual evaluation keeps this rig out of every existing gameplay CinemachineBrain.
        virtualCamera.Lens.FieldOfView = 45; vcamObject.SetActive(true);
        var shader = Resources.Load<Shader>("Shop/VectorEffects");
        lineMaterial = new Material(shader);
        rewardCells.Clear(); litCells.Clear();
        for (int i = 0; i < 30; ++i)
        {
            var color = VectorShopPanel.GradeColors[i % 3] * .16f; color.a = 1;
            var cell = Arc(5.02f,43.50f,i*12+1.5f,i*12+10.5f,color,.42f,8);
            cell.name = $"RewardCell_{i:00}_Grade{i % 3}";
            rewardCells.Add(cell);
        }
        SpeedLines();
    }
    private int NextCell(int grade)
    {
        for (int i = grade; i < rewardCells.Count; i += 3) if (!litCells.Contains(i)) return i;
        return grade;
    }
    private Vector3 CellHitPoint(int cell)
    {
        float angle = (cell * 12 + 6) * Mathf.Deg2Rad;
        return new Vector3(Mathf.Cos(angle) * 5.02f, Mathf.Sin(angle) * 5.02f, 43.5f);
    }
    private LineRenderer Ring(float radius, float z, int segments, Color color, float width)
    {
        var go = new GameObject("GateRing", typeof(LineRenderer)); go.transform.SetParent(stage.transform, false); go.layer = 31;
        var line = go.GetComponent<LineRenderer>(); line.useWorldSpace = false; line.loop = true; line.positionCount = segments; line.widthMultiplier = width; line.sharedMaterial = lineMaterial; line.startColor = line.endColor = color;
        for (int i = 0; i < segments; ++i) { float a = i * Mathf.PI * 2 / segments; line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, z)); }
        return line;
    }
    private LineRenderer Arc(float radius,float z,float startDeg,float endDeg,Color color,float width,int segments=28)
    {
        var go = new GameObject("GradeGateArc", typeof(LineRenderer)); go.transform.SetParent(stage.transform, false); go.layer = 31;
        var line = go.GetComponent<LineRenderer>(); line.useWorldSpace = false; line.loop = false; line.positionCount = segments; line.widthMultiplier = width; line.sharedMaterial = lineMaterial; line.startColor = line.endColor = color;
        for (int i = 0; i < segments; ++i)
        {
            float a = Mathf.Lerp(startDeg,endDeg,i/(float)(segments-1)) * Mathf.Deg2Rad;
            line.SetPosition(i,new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,z));
        }
        return line;
    }
    private void SpeedLines()
    {
        var go = new GameObject("SpeedLines", typeof(ParticleSystem)); go.transform.SetParent(stage.transform, false); go.transform.localPosition = new Vector3(0,0,75); go.transform.localRotation = Quaternion.Euler(0,180,0); go.layer = 31;
        var ps = go.GetComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        speedParticles=ps;
        var main = ps.main; main.startLifetime = 1.5f; main.startSpeed = 0; main.startSize = .018f; main.startColor = new Color(.75f,.85f,1); main.maxParticles = 300; main.useUnscaledTime = true;
        var velocity = ps.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.Local; velocity.z = 45;
        var emission = ps.emission; emission.rateOverTime = 85;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = 5; shape.radiusThickness = .2f;
        var renderer = ps.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = lineMaterial; renderer.renderMode = ParticleSystemRenderMode.Stretch; renderer.lengthScale = 5; renderer.velocityScale = .15f;
        ps.Play();
    }
    private void Burst(Vector3 position, Color color)
    {
        var go = new GameObject("GradeImpact", typeof(ParticleSystem)); go.transform.SetParent(stage.transform, false); go.transform.localPosition = position; go.layer = 31;
        var ps = go.GetComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main; main.loop = false; main.startLifetime = .32f; main.startSpeed = 3; main.startSize = .025f; main.startColor = color; main.useUnscaledTime = true;
        var emission = ps.emission; emission.rateOverTime = 0;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere;
        ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = lineMaterial; ps.Play(); ps.Emit(18);
        var sparkRenderer=ps.GetComponent<ParticleSystemRenderer>();sparkRenderer.renderMode=ParticleSystemRenderMode.Stretch;sparkRenderer.velocityScale=.04f;sparkRenderer.lengthScale=1.8f;
    }
    private void Finish()
    {
        routine = null;
        if(revealSound)revealSound.Stop();
        AwaitingAdvance = false;
        Multiple = false;
        Position = 0;
        Cleanup();
        CurrentPhase = Phase.Idle;
    }
    private void InvokeComplete()
    {
        if (completionInvoked) return;
        completionInvoked = true;
        var complete = onComplete;
        onComplete = null;
        complete?.Invoke();
    }
    private void Cleanup()
    {
        RenderPipelineManager.beginCameraRendering -= BeginPresentationCamera;
        RenderPipelineManager.endCameraRendering -= EndPresentationCamera;
        if (fogOverridden) { RenderSettings.fog = savedFog; fogOverridden = false; }
        tunnel.Clear();
        rewardCells.Clear(); litCells.Clear();
        if (overlay != null) { overlay.GetComponent<RawImage>().texture = null; overlay.SetActive(false); }
        if (stage != null) { stage.SetActive(false); Destroy(stage); }
        if (texture != null) { texture.Release(); Destroy(texture); }
        if (lineMaterial != null) Destroy(lineMaterial);
        if(postProfile!=null) {foreach(var component in postProfile.components) Destroy(component);Destroy(postProfile);postProfile=null;}
        stage = null; texture = null; lineMaterial = null;
    }
    private void BeginPresentationCamera(ScriptableRenderContext context, Camera camera)
    {
        if (camera != output) return;
        savedFog = RenderSettings.fog; fogOverridden = true; RenderSettings.fog = false;
    }
    private void EndPresentationCamera(ScriptableRenderContext context, Camera camera)
    {
        if (camera != output || !fogOverridden) return;
        RenderSettings.fog = savedFog; fogOverridden = false;
    }
}
