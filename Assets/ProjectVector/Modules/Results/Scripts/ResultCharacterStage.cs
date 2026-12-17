using UnityEngine;

// Every model, camera and pose is saved in the scene. No runtime UI/model creation.
public sealed class ResultCharacterStage : MonoBehaviour
{
    public Camera stageCamera;
    public Transform closePose, settledPose;
    public GameObject[] models;
    public Animator[] animators;
    public GameObject[] maps;
    bool celebrating, posed;
    Transform neck, torso;
    Quaternion neckBase, torsoBase;
    float poseStart;

    void RestorePose()
    {
        if (!posed) return;
        if (neck) neck.localRotation=neckBase;
        if (torso) torso.localRotation=torsoBase;
        posed=false;
    }
    void OnDisable() => RestorePose();
    void Update() => RestorePose();

    void LateUpdate()
    {
        if (!celebrating || !neck || !torso || !neck.gameObject.activeInHierarchy) return;
        float t=Time.unscaledTime-poseStart;
        if (t>1.7f) return;
        // Add a glance, nod, or shoulder turn over the animator, fading back
        // to its authored pose before the next screen.
        float weight=Mathf.SmoothStep(0,1,t/.48f)*Mathf.SmoothStep(1,0,(t-.9f)/.8f);
        Vector3 angles=SelectedCharacter switch
        {
            0 => new Vector3(-4,9,-5),
            1 => new Vector3(8,-4,0),
            2 => new Vector3(-2,-11,3),
            _ => new Vector3(-6,6,8)
        };
        neckBase=neck.localRotation;
        torsoBase=torso.localRotation;
        posed=true;
        torso.localRotation=torsoBase*Quaternion.Euler(0,-angles.y*weight*.65f,0);
        neck.localRotation=neckBase*Quaternion.Euler(angles*weight);
    }

    public int SelectedMap { get; private set; }
    public void SelectMap(string mapName)
    {
        SelectedMap = string.Equals(mapName, "City", System.StringComparison.OrdinalIgnoreCase) ? 3 : string.Equals(mapName, "Construction", System.StringComparison.OrdinalIgnoreCase) ? 2 : string.Equals(mapName, "Desert", System.StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        for (int i = 0; i < maps.Length; i++) maps[i].SetActive(i == SelectedMap);
    }
    public int SelectedCharacter { get; private set; } = -1;
    public void Select(int characterId, bool celebrate, int style=0)
    {
        RestorePose();
        neck=torso=null;
        poseStart=Time.unscaledTime;
        celebrating=celebrate;
        SelectedCharacter = characterId >= 0 && characterId < models.Length ? characterId : -1;
        for (int i = 0; i < models.Length; ++i)
        {
            models[i].SetActive(i == SelectedCharacter);
            if (i != SelectedCharacter) continue;
            if (Application.isPlaying) OutfitPalette.Apply(models[i],i,style);
            if (animators[i] == null) continue;
            var animator = animators[i];
            animator.Rebind(); animator.Update(0);
            if (celebrate && animator.isHuman)
            {
                neck=animator.GetBoneTransform(HumanBodyBones.Head);
                torso=animator.GetBoneTransform(HumanBodyBones.Spine);
            }
            animator.Play(celebrate ? "Celebrate" : "Idle", 0, 0);
            animator.Update(0);
        }
        SetFraming(0);
    }
    public void SetFraming(float progress)
    {
        float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress));
        stageCamera.transform.position = Vector3.Lerp(closePose.position, settledPose.position, t);
        stageCamera.transform.rotation = Quaternion.Slerp(closePose.rotation, settledPose.rotation, t);
        stageCamera.fieldOfView = Mathf.Lerp(34, 38, t);
        if (!celebrating || SelectedCharacter<0 || t<=0 || t>=1) return;
        // Push past the shoulder on the way out. Keep the authored first
        // and last frame exact for the reward and scoreboard transitions.
        float arc=Mathf.Sin(t*Mathf.PI);
        float angle=SelectedCharacter switch { 0=>6f, 1=>-4f, 2=>3f, _=>-7f };
        Vector3 focus=models[SelectedCharacter].transform.position;
        focus.y=stageCamera.transform.position.y;
        stageCamera.transform.RotateAround(focus,Vector3.up,angle*arc);
        stageCamera.fieldOfView-=arc*(SelectedCharacter==3?1.8f:.9f);
    }
    public void HideCharacters()
    {
        foreach (var model in models) model.SetActive(false);
    }
}
