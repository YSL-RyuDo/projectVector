using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;

// Owns only temporary shop preview objects; gameplay prefabs and their materials are never edited.
public sealed class VectorShopPreview : MonoBehaviour, IDragHandler, IScrollHandler, IPointerClickHandler
{
    private GameObject stage, pivot;
    private static readonly HashSet<int> occupiedStages = new();
    private int stageSlot = -1;
    private RenderTexture texture;
    private Camera previewCamera;
    private readonly List<Material> previewMaterials = new();
    public int ColoredSlots { get; private set; }
    private Transform modelRoot;
    private Renderer[] modelRenderers;
    private static readonly int Edge = Shader.PropertyToID("_EdgeColor");
    private static readonly int Sweep = Shader.PropertyToID("_Sweep");
    private bool presenting, manual, characterPreview, receipt;
    public ShopStageGraphic studio;
    private static readonly int RevealProgress = Shader.PropertyToID("_Reveal");
    private float yaw, zoom, elapsed, pan, halfHeight;
    private bool movedVertically;

    // Leave a small margin beyond the top and bottom of the visible model.
    private float PanLimit => Mathf.Max(0f, halfHeight * zoom - .83f * previewCamera.orthographicSize);
    private void ApplyPan()
    {
        float limit = PanLimit;
        pan = movedVertically ? Mathf.Clamp(pan, -limit, limit) : characterPreview ? limit : 0f;
        if (zoom <= 1f) { pan = 0; movedVertically = false; }
        pivot.transform.localPosition = Vector3.down * pan;
    }

    public void Present(GameObject prefab, Color grade, bool character, int outfit = -1,int style = 0)
    {
        Show(prefab,outfit,style);
        if (!pivot) return;
        presenting = true;
        // Render this isolated stage once after the animator has evaluated, even when
        // the main camera is throttled or the window is running in the background.
        previewCamera.enabled = false;
        characterPreview = character;
        Color previewTint=character && (uint)outfit<4 && style>=1 && style<=4
            ? (Color)OutfitPalette.Swatches[OutfitPalette.Index(outfit,style)] : grade;
        previewCamera.orthographic = true;
        // Size the frame from the centered model, leaving room for hair and idle poses.
        var modelBounds = VisibleBounds();
        halfHeight = modelBounds.extents.y;
        float diameter = Mathf.Max(modelBounds.size.y, new Vector2(modelBounds.size.x,modelBounds.size.z).magnitude);
        previewCamera.orthographicSize = Mathf.Max(.01f,diameter * (character ? .585f : .61f));
        if (studio) studio.Prepare(outfit, previewTint, false);
        foreach (var material in previewMaterials) material.SetColor(Edge, previewTint);
        ResetView();
    }

    public const float MythDuration = 2.1f;
    private bool mythReceipt;

    public bool PresentReceipt(GameObject prefab, Color accent, bool mythic = false, int outfit = -1, int style = 0)
    {
        Show(prefab,outfit,style);
        if (!pivot) return false;
        presenting = receipt = true;
        mythReceipt = mythic;
        characterPreview = outfit >= 0;
        previewCamera.enabled = false;
        previewCamera.orthographic = true;
        pivot.transform.localRotation = Quaternion.identity;
        var bounds = VisibleBounds();
        float width = new Vector2(bounds.size.x,bounds.size.z).magnitude;
        // Fit both long and compact silhouettes in the space between the grade and title.
        float frame = characterPreview
            ? Mathf.Max(.01f, width / .76f, bounds.size.y / .405f)
            : Mathf.Max(.01f, width / .87f, (bounds.size.y + .12f * width) / .38f);
        previewCamera.orthographicSize = frame * .5f;
        foreach (var material in previewMaterials) material.SetColor(Edge,accent);
        studio.Prepare(-1,accent,mythic,true);
        ResetView();
        return true;
    }

    private void ResetView()
    {
        manual = false;
        elapsed = 0;
        zoom = 1;
        pan = 0f;
        movedVertically = false;
        if (!receipt) pivot.transform.localPosition = Vector3.zero;
        yaw = characterPreview ? 180f : receipt ? 97f : 113f;
        Animate(0);
    }

    private void Update()
    {
        if (presenting && pivot) Animate(Time.captureDeltaTime > 0 ? Time.captureDeltaTime : Time.unscaledDeltaTime);
    }

    private void LateUpdate()
    {
        if (presenting && previewCamera) previewCamera.Render();
    }

    private void Animate(float dt)
    {
        bool entering = elapsed <= (mythReceipt ? MythDuration : .95f);
        elapsed += dt;
        float arrival = Mathf.Clamp01(elapsed / MythDuration);
        float t = mythReceipt ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(.04f,.81f,arrival)) : Mathf.Clamp01(elapsed / .85f);
        float remaining = (1-t)*(1-t)*(1-t);
        if (studio && entering) studio.Focus(mythReceipt ? arrival : 1 - remaining);
        if (!manual)
        {
            float turn = Mathf.Sin(Mathf.Max(0, elapsed-.85f)*.65f) * (characterPreview ? 6 : 9);
            pivot.transform.localRotation = receipt && !characterPreview
                ? Quaternion.AngleAxis(7f + 7f*remaining,Vector3.forward) * Quaternion.Euler(0,yaw + 51f*remaining + turn*.55f,0)
                : Quaternion.Euler(0,yaw + 30*remaining + turn,0);
        }
        pivot.transform.localScale = Vector3.one * (zoom * (1 - .09f*remaining));
        if (mythReceipt && entering)
        {
            pivot.transform.localScale = Vector3.one * (1 + .32f*remaining);
            foreach (var material in previewMaterials)
            {
                material.SetFloat(RevealProgress,arrival);
                material.SetFloat(Sweep,Mathf.Lerp(-.3f,1.6f,Mathf.InverseLerp(.32f,.88f,arrival)));
            }
        }
        else if (entering)
        {
            float sweep = Mathf.Lerp(-.28f,1.55f,elapsed/.95f);
            foreach (var material in previewMaterials) material.SetFloat(Sweep,sweep);
        }
    }

    public void OnScroll(PointerEventData data)
    {
        if (!presenting || receipt || !pivot) return;
        zoom = Mathf.Clamp(zoom + .1f * data.scrollDelta.y, .7f, characterPreview ? 2.6f : 1.6f);
        ApplyPan();
    }

    public void OnPointerClick(PointerEventData data)
    {
        if (presenting && data.button == PointerEventData.InputButton.Left && data.clickCount == 2)
            ResetView();
    }

    public void Show(GameObject prefab,int outfit = -1,int style = 0)
    {
        Clear();
        if (prefab == null) return;
        stage = new GameObject("ShopPreviewStage");
        stageSlot = 0;
        while (occupiedStages.Contains(stageSlot)) ++stageSlot;
        occupiedStages.Add(stageSlot);
        stage.transform.position = new Vector3(10000 + stageSlot * 500, 10000, 10000);
        stage.SetActive(false);
        pivot = new GameObject("RotationPivot");
        pivot.transform.SetParent(stage.transform, false);
        modelRoot = new GameObject("ModelCenter").transform;
        modelRoot.SetParent(pivot.transform, false);
        var model = Instantiate(prefab, modelRoot, false);
        foreach (var script in model.GetComponentsInChildren<MonoBehaviour>(true)) script.enabled = false;
        foreach (var camera in model.GetComponentsInChildren<Camera>(true)) camera.enabled = false;
        foreach (var light in model.GetComponentsInChildren<Light>(true)) light.enabled = false;
        foreach (var audio in model.GetComponentsInChildren<AudioSource>(true)) audio.enabled = false;
        foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        foreach (var body in model.GetComponentsInChildren<Rigidbody>(true)) body.isKinematic = true;
        foreach (var animator in model.GetComponentsInChildren<Animator>(true))
        { animator.applyRootMotion = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
        foreach (Transform child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
        model.SetActive(true);
        stage.SetActive(true);
        foreach (var animator in model.GetComponentsInChildren<Animator>())
            if (animator.runtimeAnimatorController != null) animator.Update(0);
        var renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) { Clear(); return; }
        modelRenderers = renderers;
        // Skinned renderer bounds can include animation padding far beyond the actual body.
        var bounds = VisibleBounds();
        // Keep Haeun on the same vertical axis as the character panel. Hair and
        // sleeve bounds are asymmetric, so only use them for vertical framing.
        var center = bounds.center;
        if (outfit == 2)
        {
            center.x = model.transform.position.x;
            center.z = model.transform.position.z;
        }
        modelRoot.position += stage.transform.position - center;
        ApplyPreviewMaterials(renderers);
        ColoredSlots = outfit >= 0 ? OutfitPalette.Apply(model,outfit,style) : 0;
        float size = Mathf.Max(0.1f, bounds.size.magnitude);
        var cameraObject = new GameObject("ShopPreviewCamera", typeof(Camera));
        cameraObject.transform.SetParent(stage.transform, false);
        cameraObject.transform.localPosition = new Vector3(0, 0, -size * 1.1f);
        previewCamera = cameraObject.GetComponent<Camera>();
        previewCamera.useOcclusionCulling = false;
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(0, 0, 0, 0);
        previewCamera.cullingMask = 1 << 31;
        previewCamera.nearClipPlane = size * 0.01f;
        previewCamera.farClipPlane = size * 6f;
        previewCamera.fieldOfView = 45f;
        previewCamera.allowHDR = false;
        texture = new RenderTexture(1024, 1024, 24, RenderTextureFormat.ARGB32);
        texture.Create();
        previewCamera.targetTexture = texture;
        GetComponent<RawImage>().texture = texture;
        bool character = model.GetComponentInChildren<Animator>(true) != null;
        // The preview camera looks along +Z; imported characters face +Z by default.
        float facing = character ? 180 : 160;
        pivot.transform.localRotation = Quaternion.Euler(0, facing, 0);
    }
    private Bounds VisibleBounds()
    {
        var result = new Bounds(); bool first = true;
        foreach (var renderer in modelRenderers)
        {
            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            var bounds = renderer.bounds;
            if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
            {
                var local = skinned.sharedMesh.bounds; var matrix = skinned.transform.localToWorldMatrix;
                bounds = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
                for (int i = 0; i < 8; ++i)
                    bounds.Encapsulate(matrix.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,
                        new Vector3((i&1)==0?-1:1, (i&2)==0?-1:1, (i&4)==0?-1:1))));
            }
            if (first) { result = bounds; first = false; } else result.Encapsulate(bounds);
        }
        return result;
    }
    private void ApplyPreviewMaterials(Renderer[] renderers)
    {
        var shader = Resources.Load<Shader>("Shop/VectorPreview");
        if (shader == null) return;
        foreach (var renderer in renderers)
        {
            var source = renderer.sharedMaterials;
            var replacements = new Material[source.Length];
            for (int i = 0; i < source.Length; ++i)
            {
                var material = new Material(shader); previewMaterials.Add(material); replacements[i] = material;
                CopyAlbedo(source[i], material);
            }
            renderer.sharedMaterials = replacements;
        }
    }
    private static void CopyAlbedo(Material source, Material target)
    {
        if (source == null) return;
        foreach (var property in new[] { "_BaseMap", "_MainTex", "_BaseColorMap" })
            if (source.HasProperty(property) && source.GetTexture(property) != null)
            {
                target.SetTexture("_BaseMap", source.GetTexture(property));
                target.SetTextureScale("_BaseMap", source.GetTextureScale(property));
                target.SetTextureOffset("_BaseMap", source.GetTextureOffset(property));
                break;
            }
        target.SetColor("_BaseColor", source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") :
            source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
    }
    public IEnumerator Reveal(float seconds, bool character, System.Action<float> present, System.Func<bool> cancel = null)
    {
        if (!pivot) { present(1); yield break; }
        var bounds = VisibleBounds();
        float diameter = Mathf.Max(.01f, bounds.size.y, new Vector2(bounds.size.x,bounds.size.z).magnitude);
        var origin = previewCamera.transform.localPosition;
        previewCamera.orthographic = true;
        foreach (var material in previewMaterials)
            material.SetColor(Edge, new Color(1,.71f,.36f));

        // Pull out of the portrait framing into the fitted, draggable item view.
        float time = 0;
        while (pivot)
        {
            if (cancel != null && cancel()) yield break;
            float t = Mathf.Clamp01(time / seconds);
            float settle = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.08f,.86f,t));
            float close = (1-settle)*(1-settle);
            previewCamera.orthographicSize = diameter * (character ? .606f - .325f*close : .556f - .14f*close);
            previewCamera.transform.localPosition = origin + Vector3.up * (character ? diameter * .254f * close : 0);
            pivot.transform.localRotation = Quaternion.Euler(0, (character ? 174 : 102) + close * (character ? 42 : 53), character ? 0 : 9);
            foreach (var material in previewMaterials) material.SetFloat(RevealProgress,t);
            present(t);
            if (t >= 1) break;
            yield return null;
            time += Time.captureDeltaTime > 0 ? Time.captureDeltaTime : Time.unscaledDeltaTime;
        }
        if (!pivot) yield break;
        foreach (var animator in pivot.GetComponentsInChildren<Animator>())
            foreach (var parameter in animator.parameters)
                if (parameter.name == "Greeting" && parameter.type == AnimatorControllerParameterType.Trigger)
                    animator.SetTrigger("Greeting");
    }
    public void OnDrag(PointerEventData data)
    {
        if (data.button == PointerEventData.InputButton.Left && pivot != null)
        {
            if (presenting && !receipt && zoom > 1f && data.delta.y != 0f)
            {
                var rect = (RectTransform)transform;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, data.position, data.pressEventCamera, out var now)
                    && RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, data.position - data.delta, data.pressEventCamera, out var before))
                {
                    movedVertically = true;
                    pan -= (now.y - before.y) * 2f * previewCamera.orthographicSize / Mathf.Max(1f, rect.rect.height);
                    ApplyPan();
                }
            }
            manual = true;
            pivot.transform.Rotate(Vector3.up, -data.delta.x * 0.5f, Space.World);
        }
    }
    private void OnDisable() => Clear();
    private void OnDestroy() => Clear();
    private void Clear()
    {
        presenting = receipt = mythReceipt = false;
        previewCamera = null;
        foreach (var material in previewMaterials) if (material != null) Destroy(material);
        previewMaterials.Clear(); modelRoot = null; modelRenderers = null;
        if (stage != null) { stage.SetActive(false); Destroy(stage); }
        if (texture != null) { texture.Release(); Destroy(texture); }
        if (TryGetComponent<RawImage>(out var image)) image.texture = null;
        stage = null; pivot = null; texture = null;
        if (stageSlot >= 0) occupiedStages.Remove(stageSlot);
        stageSlot = -1;
    }
}
