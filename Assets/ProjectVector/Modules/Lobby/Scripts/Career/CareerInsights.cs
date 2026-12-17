using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CareerInsights : MonoBehaviour
{
    [Serializable] public sealed class Card
    {
        public TMP_Text record, kda, damage;
        public TMP_Text[] scores;
        public Image[] bars;
    }
    [Serializable] public sealed class Column
    {
        public Image bar;
        public TMP_Text number, reason, score;
    }

    public GameObject dashboard, timeline;
    public Button open, close, previous, next;
    public TMP_Text scope, caption;
    public Card[] cards;
    public Column[] columns;
    CareerMatchData current;
    int start;
    static readonly string[] Reasons = { "종료", "전멸", "폭파", "전멸", "시간", "해제", "항복" };

    public void Bind()
    {
        open.onClick.AddListener(() => dashboard.SetActive(true));
        close.onClick.AddListener(() => dashboard.SetActive(false));
        previous.onClick.AddListener(() => Draw(start - columns.Length));
        next.onClick.AddListener(() => Draw(start + columns.Length));
    }
    void OnDisable()
    {
        if (dashboard) dashboard.SetActive(false);
    }

    public void SetTotals(CareerCharacterCombat[] data)
    {
        scope.text = data == null ? "캐릭터 통계를 불러올 수 없습니다" :
            "전체 시즌   /   일반 · 랭크 · 데스매치     |     피해·점수는 경기당 평균   /   막대는 점수 구성비";
        for (int i = 0; i < cards.Length; ++i)
        {
            var card = cards[i];
            var row = data != null && i < data.Length ? data[i] : null;
            bool played = row != null && row.matches > 0;
            card.record.text = played ? $"{row.matches:N0}경기    MVP {row.mvp:N0}회" : data == null ? "—" : "경기 기록 없음";
            card.kda.text = played ? $"{row.kills:N0}   /   {row.deaths:N0}   /   {row.assists:N0}" : "—";
            card.damage.text = played ? $"{(double)row.damage/row.matches:N0}" : "—";
            for (int j = 0; j < card.bars.Length; ++j)
            {
                int score = !played ? 0 : j == 0 ? row.attack : j == 1 ? row.skill : row.teamwork;
                double sum = played ? (double)row.attack + row.skill + row.teamwork : 0;
                card.scores[j].text = played ? $"{(double)score/row.matches:N0}" : "—";
                card.bars[j].fillAmount = sum <= 0 ? 0 : (float)(score / sum);
            }
        }
    }

    public void ShowMatch(CareerMatchData match)
    {
        current = match;
        timeline.SetActive(match != null);
        if (match != null) Draw(0);
    }

    void Draw(int offset)
    {
        var log = current.isDeathmatch ? "" : current.rounds ?? "";
        start = Mathf.Clamp(offset, 0, Math.Max(0, log.Length - 1));
        previous.gameObject.SetActive(start > 0);
        next.gameObject.SetActive(start + columns.Length < log.Length);
        caption.text = log.Length == 0 ? (current.isDeathmatch ? "데스매치 · 개인전" : "라운드 기록 없음") :
            "라운드별 점수 차\n<size=16><color=#63DFD5>우리 팀 승</color>   <color=#FF8C93>상대 승</color></size>";
        int ours = 0, theirs = 0;
        for (int i = 0; i < start + columns.Length; ++i)
        {
            bool visible = i < log.Length;
            char code = visible ? log[i] : 'A';
            bool teamB = code >= 'a';
            bool won = teamB == (current.myTeam == 1);
            int reason = code - (teamB ? 'a' : 'A');
            // A surrender gives the final score but no extra played rounds.
            if (visible && reason != 6)
            {
                if (won) ++ours; else ++theirs;
            }
            if (i < start) continue;
            var column = columns[i-start];
            column.bar.enabled = visible;
            column.number.enabled = column.reason.enabled = column.score.enabled = visible;
            if (!visible) continue;
            column.number.text = $"R{i+1:D2}";
            column.score.text = reason == 6 ? "—" : $"{ours}:{theirs}";
            column.reason.text = Reasons[reason >= 0 && reason < Reasons.Length ? reason : 0];
            column.reason.color = column.bar.color = won ? new Color32(99,223,213,255) : new Color32(255,140,147,255);
            column.bar.fillAmount = Mathf.Clamp01(.10f + Mathf.Abs(ours - theirs) * .10f);
        }
    }
}
