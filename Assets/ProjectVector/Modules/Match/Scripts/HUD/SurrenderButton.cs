using UnityEngine;
using UnityEngine.UI;
using TMPro;

public sealed class SurrenderButton : MonoBehaviour
{
    public Button button;
    public TMP_Text label;
    float confirm;
    void Awake(){button.onClick.AddListener(Click);}
    void OnEnable(){confirm=0;Refresh();}
    void Update(){Refresh();}
    void OnDisable(){confirm=0;if(button)button.gameObject.SetActive(false);}
    bool FromMatch => VectorSettingsPanel.Instance && VectorSettingsPanel.Instance.MatchPauseOpen &&
        ProjectVector.Core.SceneCatalog.IsMatch(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    public void Refresh()
    {
        var tools=MatchTools.Instance;
        bool visible=FromMatch && tools && tools.ShowProposal;
        if(button.gameObject.activeSelf!=visible)button.gameObject.SetActive(visible);
        if(!visible){confirm=0;return;}
        button.interactable=tools.CanStart;
        if(!tools.Unlocked){
            confirm=0;
            label.text=$"항복  ·  {MatchTools.FirstVoteRound}라운드부터";
            return;
        }
        label.text=Time.unscaledTime<confirm ? "한 번 더 눌러 찬성" : "항복 투표";
    }
    void Click()
    {
        if(!FromMatch || !MatchTools.Instance || !MatchTools.Instance.CanStart)return;
        if(Time.unscaledTime>=confirm){confirm=Time.unscaledTime+4;Refresh();return;}
        confirm=0;
        if(MatchTools.Instance && MatchTools.Instance.Send(0)) VectorSettingsPanel.Instance.Close();
        else label.text="연결 확인 필요";
    }
}
