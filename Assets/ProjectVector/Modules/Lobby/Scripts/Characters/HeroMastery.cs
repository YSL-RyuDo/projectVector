using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Existing server mastery, cumulative across seasons. Titles and insignia are
// derived from the same points, with no second reward wallet or claim state.
public sealed class HeroMastery : MonoBehaviour
{
    public TMP_Text level, progress, next;
    public Image fill;
    public CareerMedal emblem;
    static readonly int[] Ranks={5,10,20,30,40,50};
    static readonly string[,] Titles={
        {"개척자","길잡이","돌파의 별","개전의 섬광","지평선 너머","새벽의 선봉장"},
        {"관측자","설계자","전장의 눈","안개의 지휘자","완벽한 통제","시야의 지배자"},
        {"파수꾼","수호자","철벽 수비","마지막 보루","불굴의 방벽","절대 수호자"},
        {"질주자","추격자","속도의 끝","번개 같은 발","한계 돌파","폭풍의 선두"}
    };
    public static int Floor(int level) => 100*(level-1)+10*(level-1)*(level-2);
    public static int Level(int points)
    {
        int level=1;
        while(level<50 && points>=Floor(level+1)) level++;
        return level;
    }

    int hero=-1;
    NetworkManager owner;
    public void Bind(int id)
    {
        if(owner)owner.MasteryUpdated-=Refresh;
        owner=NetworkManager.Instance;
        if(owner)owner.MasteryUpdated+=Refresh;
        hero=id;
        Refresh();
    }
    void OnDestroy(){ if(owner)owner.MasteryUpdated-=Refresh; }

    void Refresh()
    {
        bool known=owner && owner.MasteryPoints!=null && (uint)hero<4;
        gameObject.SetActive(known);
        if(!known)return;
        int points=owner.MasteryPoints[hero], lv=Level(points), tier=0;
        while(tier<Ranks.Length && lv>=Ranks[tier]) tier++;
        string title=tier==0?"숙련도":Titles[hero,tier-1];
        level.text=$"Lv.{lv}   {title}";
        bool max=lv==50;
        int earned=points-Floor(lv), needed=Floor(lv+1)-Floor(lv);
        progress.text=max?$"MASTER    {points:N0} P":$"{earned:N0} / {needed:N0} P";
        fill.fillAmount=max?1:earned/(float)needed;
        next.text=max?"모든 칭호 달성":$"Lv.{Ranks[tier]}    {Titles[hero,tier]}    ·    {Floor(Ranks[tier])-points:N0} P 남음";
        emblem.Display(hero,true,tier>0,tier,hero);
    }

    void Update()
    {
        if(!owner || owner.MasteryPoints==null || (uint)hero>=4)return;
        if(owner.MasteryPoints[hero]>=Floor(40))
            emblem.transform.localScale=Vector3.one*(1+.045f*Mathf.Sin(Time.unscaledTime*2.8f));
    }
}
